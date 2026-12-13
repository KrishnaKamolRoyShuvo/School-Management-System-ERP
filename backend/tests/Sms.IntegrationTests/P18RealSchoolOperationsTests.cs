using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sms.Contracts.Exams;
using Sms.Contracts.Fees;
using Sms.Contracts.Foundation;
using Sms.Contracts.Hr;
using Sms.Contracts.Operations;
using Sms.Contracts.People;
using Sms.Contracts.Portal;
using Sms.Contracts.Reports;
using Sms.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P19OpsPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p18")
            .WithUsername("sms_p18")
            .WithPassword("sms_p18_pwd")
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

public sealed class P18RealSchoolOperationsTests(P19OpsPostgresFixture fixture)
    : IClassFixture<P19OpsPostgresFixture>
{
    [Fact]
    public async Task P18_RealSchoolOperations_EndToEnd_Flows_Pass_With_Real_Postgres16()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = fixture.ConnectionString,
                    ["DATABASE_URL"] = fixture.ConnectionString,
                    ["DEMO_MODE"] = "true",
                    ["JWT_SIGNING_KEY"] = "SmsIntegrationTestSigningKey2026ForHmacSha256MustBeLongEnough!",
                    ["FIELD_ENCRYPTION_KEY_BASE64"] = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()),
                    ["BLIND_INDEX_HMAC_KEY_BASE64"] = Convert.ToBase64String(Enumerable.Range(33, 32).Select(i => (byte)i).ToArray()),
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(options => options.UseNpgsql(fixture.ConnectionString));
            });
        });

        using var client = factory.CreateClient();

        // 1. Initialize Demo Workspace (seeds institution, branch, students, sections, fees, employees, exams)
        var wsRes = await client.PostAsJsonAsync("/api/v1/demo/workspace/init", new InitDemoWorkspaceRequest());
        wsRes.EnsureSuccessStatusCode();
        var ws = (await wsRes.Content.ReadFromJsonAsync<DemoWorkspaceInfoDto>())!;

        async Task<string> LoginDemoRoleAsync(string roleCode)
        {
            var cred = ws.DemoCredentials.First(c => c.RoleCode == roleCode);
            var step1 = await client.PostAsJsonAsync("/api/v1/auth/login",
                new LoginRequest(cred.Username, cred.DemoPassword, "MobileJwt", ws.WorkspaceCode, roleCode));
            step1.EnsureSuccessStatusCode();
            var step1Body = (await step1.Content.ReadFromJsonAsync<LoginResponse>())!;
            var step2 = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
                new VerifyTwoFactorRequest(step1Body.PendingSessionId!.Value, cred.DemoTotpBypassCode));
            step2.EnsureSuccessStatusCode();
            return (await step2.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken!;
        }

        // 2. Teacher posts homework, lesson plan, behavior remark
        var teacherToken = await LoginDemoRoleAsync("TEACHER");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);

        var acadOverview = (await (await client.GetAsync("/api/v1/academics/overview")).Content.ReadFromJsonAsync<AcademicOverviewDto>())!;
        var students = (await (await client.GetAsync("/api/v1/people/students")).Content.ReadFromJsonAsync<List<StudentProfileDto>>())!;
        var section = acadOverview.Sections.First();
        var subject = acadOverview.Subjects.First();
        var student = students.First();

        var hwRes = await client.PostAsJsonAsync("/api/v1/operations/homework", new CreateHomeworkRequest(
            ws.BranchId, section.Id, subject.Id, "Algebra Worksheet 4", "বীজগণিত অনুশীলনী ৪",
            "Solve exercises 1 to 10.", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3))));
        hwRes.EnsureSuccessStatusCode();
        var hw = (await hwRes.Content.ReadFromJsonAsync<HomeworkAssignmentDto>())!;

        var lpRes = await client.PostAsJsonAsync("/api/v1/operations/lesson-plans", new CreateLessonPlanRequest(
            ws.BranchId, section.Id, subject.Id, "Quadratic Equations", DateOnly.FromDateTime(DateTime.UtcNow), 45, "Cover factoring"));
        lpRes.EnsureSuccessStatusCode();
        var lp = (await lpRes.Content.ReadFromJsonAsync<LessonPlanDto>())!;

        var lpUpdRes = await client.PutAsJsonAsync($"/api/v1/operations/lesson-plans/{lp.Id}",
            new UpdateLessonPlanProgressRequest(100, "Completed in class"));
        lpUpdRes.EnsureSuccessStatusCode();
        Assert.Equal(100, (await lpUpdRes.Content.ReadFromJsonAsync<LessonPlanDto>())!.CompletionPercent);

        var brRes = await client.PostAsJsonAsync("/api/v1/operations/behavior-remarks", new CreateBehaviorRemarkRequest(
            ws.BranchId, student.StudentId, "Merit", "Assisted classmates during lab"));
        brRes.EnsureSuccessStatusCode();

        // 3. Parent submits homework, applies for child leave, sends Zero-Leak direct message, checks enriched portal
        var parentToken = await LoginDemoRoleAsync("GUARDIAN");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentToken);

        var submitHw = await client.PostAsJsonAsync($"/api/v1/operations/homework/{hw.Id}/submit",
            new SubmitHomeworkRequest(student.StudentId, "Completed in notebook"));
        submitHw.EnsureSuccessStatusCode();

        var leaveRes = await client.PostAsJsonAsync("/api/v1/operations/student-leaves",
            new CreateStudentLeaveRequest(student.StudentId, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)),
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)), "Family travel"));
        leaveRes.EnsureSuccessStatusCode();
        var studentLeave = (await leaveRes.Content.ReadFromJsonAsync<StudentLeaveApplicationDto>())!;

        var msgRes = await client.PostAsJsonAsync("/api/v1/operations/direct-messages",
            new SendDirectMessageRequest(student.StudentId, "When is the next parent-teacher meeting?"));
        msgRes.EnsureSuccessStatusCode();

        var portal = (await (await client.GetAsync("/api/v1/portal/parent")).Content.ReadFromJsonAsync<ParentPortalWorkspaceDto>())!;
        Assert.NotEmpty(portal.Children);
        Assert.Contains(portal.Children[0].Homework ?? [], h => h.AssignmentId == hw.Id && h.SubmissionStatus == "Submitted");
        Assert.Contains(portal.Children[0].LeaveApplications ?? [], l => l.LeaveId == studentLeave.Id);
        Assert.Contains(portal.Children[0].DirectMessages ?? [], m => m.MessageBody.Contains("parent-teacher"));

        // Student ID card PDF (%PDF header)
        var idPdfRes = await client.GetAsync($"/api/v1/people/students/{student.StudentId}/id-card.pdf");
        idPdfRes.EnsureSuccessStatusCode();
        var idPdfBytes = await idPdfRes.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(idPdfBytes.Take(8).ToArray()));

        // 4. Teacher approves child leave
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var approveLeave = await client.PostAsJsonAsync($"/api/v1/operations/student-leaves/{studentLeave.Id}/decision",
            new DecideStudentLeaveRequest("Approved"));
        approveLeave.EnsureSuccessStatusCode();
        Assert.Equal("Approved", (await approveLeave.Content.ReadFromJsonAsync<StudentLeaveApplicationDto>())!.Status);

        // 5. Accountant adjusts fee schedule (Discount + LateFine), checks Aging & sends 1-click reminder
        var accToken = await LoginDemoRoleAsync("ACCOUNTANT");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accToken);

        var feesOverview = (await (await client.GetAsync("/api/v1/fees/overview")).Content.ReadFromJsonAsync<FeesOverviewDto>())!;
        var unpaidSchedule = feesOverview.Schedules.First(s => s.NetAmountBdt > s.PaidAmountBdt);

        var fineRes = await client.PostAsJsonAsync($"/api/v1/fees/schedules/{unpaidSchedule.ScheduleId}/adjustment",
            new AdjustFeeScheduleRequest("LateFine", 150m, "Late tuition fine"));
        fineRes.EnsureSuccessStatusCode();
        Assert.Equal(unpaidSchedule.NetAmountBdt + 150m, (await fineRes.Content.ReadFromJsonAsync<FeeScheduleAdjustmentResultDto>())!.NetAmountBdt);

        var discRes = await client.PostAsJsonAsync($"/api/v1/fees/schedules/{unpaidSchedule.ScheduleId}/adjustment",
            new AdjustFeeScheduleRequest("Discount", 100m, "Sibling discount"));
        discRes.EnsureSuccessStatusCode();

        var agingRes = await client.GetAsync("/api/v1/fees/aging");
        agingRes.EnsureSuccessStatusCode();
        var aging = (await agingRes.Content.ReadFromJsonAsync<FeeAgingReportDto>())!;
        Assert.Equal(4, aging.Buckets.Count);

        var remindRes = await client.PostAsJsonAsync("/api/v1/fees/defaulters/remind",
            new SendFeeRemindersRequest(ws.BranchId, [unpaidSchedule.ScheduleId], null));
        remindRes.EnsureSuccessStatusCode();
        Assert.True((await remindRes.Content.ReadFromJsonAsync<SendFeeRemindersResponse>())!.RemindedCount >= 1);

        // 6. HR Manager checks Attendance-to-Payroll preview, creates Staff Loan, exports MPO Split CSV
        var hrToken = await LoginDemoRoleAsync("HR_MANAGER");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", hrToken);

        var employees = (await (await client.GetAsync("/api/v1/people/employees")).Content.ReadFromJsonAsync<List<EmployeeProfileDto>>())!;
        var emp = employees.First();
        var loanRes = await client.PostAsJsonAsync("/api/v1/hr/loans", new CreateStaffLoanRequest(
            ws.BranchId, emp.EmployeeId, 12000m, 1000m, "Festival salary advance"));
        loanRes.EnsureSuccessStatusCode();

        var previewRes = await client.GetAsync(
            $"/api/v1/hr/payroll/attendance-preview?branchId={ws.BranchId}&year={DateTime.UtcNow.Year}&month={DateTime.UtcNow.Month}");
        previewRes.EnsureSuccessStatusCode();

        var hrOverview = (await (await client.GetAsync("/api/v1/hr/overview")).Content.ReadFromJsonAsync<HrOverviewDto>())!;
        Assert.NotEmpty(hrOverview.StaffLoans);
        if (hrOverview.PayrollRuns.Count > 0)
        {
            var mpoRes = await client.GetAsync($"/api/v1/hr/payroll-runs/{hrOverview.PayrollRuns[0].Id}/mpo-split.csv");
            mpoRes.EnsureSuccessStatusCode();
            var csv = await mpoRes.Content.ReadAsStringAsync();
            Assert.Contains("MpoShareBdt,InstitutionalShareBdt", csv);
        }

        // 7. Staff checks visitor in and out + Owner inspects Branch Comparison + Exam Tabulation PDF
        var staffToken = await LoginDemoRoleAsync("STAFF");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);
        var checkinRes = await client.PostAsJsonAsync("/api/v1/operations/visitor-passes",
            new CreateVisitorGatePassRequest(ws.BranchId, "Karim Uddin", "Parent inquiry", "Principal Office"));
        checkinRes.EnsureSuccessStatusCode();
        var pass = (await checkinRes.Content.ReadFromJsonAsync<VisitorGatePassDto>())!;
        Assert.Equal("CheckedIn", pass.Status);

        var checkoutRes = await client.PostAsync($"/api/v1/operations/visitor-passes/{pass.Id}/checkout", null);
        checkoutRes.EnsureSuccessStatusCode();
        Assert.Equal("CheckedOut", (await checkoutRes.Content.ReadFromJsonAsync<VisitorGatePassDto>())!.Status);

        var ownerToken = await LoginDemoRoleAsync("OWNER");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var compRes = await client.GetAsync("/api/v1/reports/branch-comparison");
        compRes.EnsureSuccessStatusCode();
        var comp = (await compRes.Content.ReadFromJsonAsync<BranchComparisonReportDto>())!;
        Assert.NotEmpty(comp.Branches);

        var examsOverview = (await (await client.GetAsync("/api/v1/exams/overview")).Content.ReadFromJsonAsync<ExamsOverviewDto>())!;
        if (examsOverview.Terms.Count > 0)
        {
            var tabRes = await client.GetAsync($"/api/v1/exams/terms/{examsOverview.Terms[0].ExamTermId}/tabulation-sheet.pdf");
            Assert.True(tabRes.IsSuccessStatusCode, $"Status {tabRes.StatusCode}: {await tabRes.Content.ReadAsStringAsync()}");
            var tabBytes = await tabRes.Content.ReadAsByteArrayAsync();
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(tabBytes.Take(8).ToArray()));
        }
    }
}
