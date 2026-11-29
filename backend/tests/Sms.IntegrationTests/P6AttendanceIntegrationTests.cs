using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Attendance;
using Sms.Contracts.Foundation;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P6IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p6")
            .WithUsername("sms_p6")
            .WithPassword("sms_p6_pwd")
            .Build();
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        var options = new DbContextOptionsBuilder<SmsDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;
        await using var db = new SmsDbContext(options);
        await db.EnsureBoundedSchemasCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }
}

public sealed class P6AttendanceIntegrationTests(P6IsolatedPostgresFixture fixture)
    : IClassFixture<P6IsolatedPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opts => opts.UseNpgsql(fixture.ConnectionString));
            });
        });
    }

    [Fact]
    public async Task P6_DailyAndSubjectAttendance_AbsenceJobs_MakerCheckerCorrection_And_StaffLog_EndToEnd()
    {
        await using var factory = CreateFactory();
        using var saClient = factory.CreateClient();
        using var ownerClient = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await saClient.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Crescent School", "ঢাকা ক্রিসেন্ট স্কুল", "108999", "Hybrid",
            "MAIN", "Main Wing", "মূল শাখা",
            "DHKU", "Uttara Campus", "উত্তরা শাখা",
            "sa_p6", "sa_p6@school.edu.bd", "+8801711000060", "StrongPass#66", "VaultPass#666",
            "owner_p6", "owner_p6@school.edu.bd", "+8801711000061", "OwnerPass#66"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        // Login SuperAdmin + Owner separately to test Maker-Checker separation
        var saLogin = await (await saClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p6", "StrongPass#66", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var saTokens = await (await saClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(saLogin!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        saClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", saTokens!.AccessToken);

        var ownLogin = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("owner_p6", "OwnerPass#66", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var ownTokens = await (await ownerClient.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(ownLogin!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot.OwnerTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownTokens!.AccessToken);

        var cp = await saClient.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branchId = boot.InitialBranchId;

        var setup = await (await saClient.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS08", "Class 8", "অষ্টম শ্রেণি", 8,
            "MORN", "Morning", "প্রভাত", "8-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var subject = await (await saClient.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("MATH8", "Mathematics", "গণিত", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();

        var stu1 = await (await saClient.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Sadia Akter", "সাদিয়া আক্তার", new DateOnly(2012, 5, 1), "Female", "O+", "Islam",
            "Uttara", "উত্তরা", "+8801716000001", null, null, "ATT-STU-001"))).Content.ReadFromJsonAsync<StudentProfileDto>();

        var stu2 = await (await saClient.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Rakibul Islam", "রাকিবুল ইসলাম", new DateOnly(2012, 7, 1), "Male", "A+", "Islam",
            "Uttara", "উত্তরা", "+8801716000002", null, null, "ATT-STU-002"))).Content.ReadFromJsonAsync<StudentProfileDto>();

        var emp = await (await saClient.PostAsJsonAsync("/api/v1/people/employees", new CreateEmployeeRequest(
            branchId, "Karim Uddin", "করিম উদ্দিন", new DateOnly(1988, 3, 15), "Male",
            "Uttara", "উত্তরা", "+8801716000099", null, "EMP-001", "Permanent", "Mathematics", "Senior Teacher", null)))
            .Content.ReadFromJsonAsync<EmployeeProfileDto>();

        var assignRes = await saClient.PostAsJsonAsync("/api/v1/attendance/teacher-assignments",
            new AssignTeacherRequest(branchId, setup!.SessionId, emp!.EmployeeId, setup.SectionId, subject!.Id, true));
        Assert.Equal(HttpStatusCode.OK, assignRes.StatusCode);

        // 1. Mark Daily Attendance (stu1 Present, stu2 Absent, offline LAN flag = true)
        var markDate = new DateOnly(2026, 2, 14);
        var dailyRes = await (await saClient.PostAsJsonAsync("/api/v1/attendance/students/mark",
            new MarkStudentAttendanceRequest(branchId, setup.SessionId, setup.SectionId, null, markDate, "Daily", true,
            [
                new StudentAttendanceEntryInput(stu1!.StudentId, "Present", null),
                new StudentAttendanceEntryInput(stu2!.StudentId, "Absent", "Uninformed absence")
            ]))).Content.ReadFromJsonAsync<StudentAttendanceSessionDto>();
        Assert.Equal(1, dailyRes!.AbsenceJobsEnqueued);
        Assert.True(dailyRes.IsOfflineLanEntry);

        // Re-saving same Daily sheet must NOT enqueue duplicate absence job!
        var dailyResave = await (await saClient.PostAsJsonAsync("/api/v1/attendance/students/mark",
            new MarkStudentAttendanceRequest(branchId, setup.SessionId, setup.SectionId, null, markDate, "Daily", true,
            [
                new StudentAttendanceEntryInput(stu1.StudentId, "Present", null),
                new StudentAttendanceEntryInput(stu2.StudentId, "Absent", "Still absent")
            ]))).Content.ReadFromJsonAsync<StudentAttendanceSessionDto>();
        Assert.Equal(0, dailyResave!.AbsenceJobsEnqueued);

        // 2. Mark SubjectWise Attendance cleanly on the same date
        var subjRes = await saClient.PostAsJsonAsync("/api/v1/attendance/students/mark",
            new MarkStudentAttendanceRequest(branchId, setup.SessionId, setup.SectionId, subject.Id, markDate, "SubjectWise", false,
            [
                new StudentAttendanceEntryInput(stu1.StudentId, "Present", null),
                new StudentAttendanceEntryInput(stu2.StudentId, "Late", "Arrived 10m late")
            ]));
        Assert.Equal(HttpStatusCode.OK, subjRes.StatusCode);

        // 3. Maker-Checker Correction: saClient requests correction for stu2 (Absent -> Present)
        var stu2RecordId = dailyRes.Records.Single(r => r.StudentId == stu2.StudentId).RecordId;
        var corr = await (await saClient.PostAsJsonAsync("/api/v1/attendance/corrections",
            new RequestAttendanceCorrectionRequest(stu2RecordId, "Present", "Guardian submitted verified doctor note")))
            .Content.ReadFromJsonAsync<AttendanceCorrectionDto>();
        Assert.Equal("Pending", corr!.Status);

        // Self-approval by saClient MUST fail (409 SELF_APPROVAL_FORBIDDEN)
        var selfApproveRes = await saClient.PostAsJsonAsync($"/api/v1/attendance/corrections/{corr.CorrectionId}/review",
            new ReviewAttendanceCorrectionRequest(true, "Self approving"));
        Assert.Equal(HttpStatusCode.Conflict, selfApproveRes.StatusCode);

        // Owner approval succeeds & preserves original_status = 'Absent' while updating status = 'Present'!
        var ownerApprove = await (await ownerClient.PostAsJsonAsync($"/api/v1/attendance/corrections/{corr.CorrectionId}/review",
            new ReviewAttendanceCorrectionRequest(true, "Verified note at principal desk")))
            .Content.ReadFromJsonAsync<AttendanceCorrectionDto>();
        Assert.Equal("Approved", ownerApprove!.Status);

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using (var recCheck = new NpgsqlCommand(
            "SELECT status, original_status FROM attendance.student_attendance_records WHERE id = @rid;", conn))
        {
            recCheck.Parameters.AddWithValue("rid", stu2RecordId);
            await using var r = await recCheck.ExecuteReaderAsync();
            await r.ReadAsync();
            Assert.Equal("Present", r.GetString(0));
            Assert.Equal("Absent", r.GetString(1));
        }

        // Verify summary reflects corrected Present status (1/1 -> 100%)
        var summary = await saClient.GetFromJsonAsync<StudentAttendanceSummaryDto>($"/api/v1/attendance/students/{stu2.StudentId}/summary");
        Assert.Equal(1, summary!.TotalDays);
        Assert.Equal(1, summary.PresentCount);
        Assert.Equal(100m, summary.AttendancePercentage);

        // 4. Staff Attendance Marking
        var staffRes = await saClient.PostAsJsonAsync("/api/v1/attendance/staff/mark",
            new MarkStaffAttendanceRequest(branchId, emp.EmployeeId, markDate, "Present", DateTimeOffset.UtcNow.AddHours(-2), null, "On time"));
        Assert.Equal(HttpStatusCode.OK, staffRes.StatusCode);
    }
}
