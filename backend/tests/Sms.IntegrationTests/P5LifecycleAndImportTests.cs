using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Foundation;
using Sms.Contracts.Lifecycle;
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P5IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p5")
            .WithUsername("sms_p5")
            .WithPassword("sms_p5_pwd")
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

public sealed class P5LifecycleAndImportTests(P5IsolatedPostgresFixture fixture)
    : IClassFixture<P5IsolatedPostgresFixture>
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
    public async Task P5_StudentId_Rollover_Transfers_TcClearance_Duplicates_And_IdempotentImport_EndToEnd()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var boot = await (await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Bangladesh Ideal Academy", "বাংলাদেশ আইডিয়াল একাডেমি", "108777", "Hybrid",
            "GEN", "General Wing", "সাধারণ শাখা",
            "DHKU", "Uttara Campus", "উত্তরা শাখা",
            "sa_p5", "sa_p5@school.edu.bd", "+8801711000050", "StrongPass#55", "VaultPass#555",
            "owner_p5", "owner_p5@school.edu.bd", "+8801711000051", "OwnerPass#55"))).Content.ReadFromJsonAsync<BootstrapResponse>();

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p5", "StrongPass#55", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branch1Id = boot.InitialBranchId;

        // Create second branch for Branch Transfer test
        var branch2 = await (await client.PostAsJsonAsync("/api/v1/branches",
            new CreateBranchRequest("CTGA", "Agrabad Campus", "আগ্রাবাদ শাখা"))).Content.ReadFromJsonAsync<BranchDirectoryItemDto>();

        // 1. Configure & Allocate custom Student ID pattern
        var cfgRes = await client.PutAsJsonAsync("/api/v1/lifecycle/student-id-config",
            new ConfigureStudentIdRequest(wingId, "{PREFIX}-{BRANCH}-{YY}-{SEQ:4}", "BIA", 4, true));
        Assert.Equal(HttpStatusCode.OK, cfgRes.StatusCode);

        var alloc1 = await (await client.PostAsJsonAsync("/api/v1/lifecycle/student-id/allocate",
            new AllocateStudentIdRequest(branch1Id, wingId, 2026))).Content.ReadFromJsonAsync<AllocatedStudentIdDto>();
        Assert.Equal("BIA-DHKU-26-0001", alloc1!.StudentCode);

        // 2. Setup 2026 + 2027 academic structures in Branch 1 and Branch 2
        var setup2026 = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branch1Id, wingId, "2026", "Session 2026", "২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS08", "Class 8", "অষ্টম শ্রেণি", 8,
            "MORN", "Morning", "প্রভাত", "8-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var setup2027A = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branch1Id, wingId, "2027", "Session 2027", "২০২৭",
            new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31),
            "CLS09", "Class 9", "নবম শ্রেণি", 9,
            "MORN", "Morning", "প্রভাত", "9-A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var setup2027B = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branch1Id, wingId, "2027", "Session 2027", "২০২৭",
            new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31),
            "CLS09", "Class 9", "নবম শ্রেণি", 9,
            "MORN", "Morning", "প্রভাত", "9-B", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var setupCtg = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branch2!.Id, wingId, "2027", "Session 2027", "২০২৭",
            new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31),
            "CLS09", "Class 9", "নবম শ্রেণি", 9,
            "MORN", "Morning", "প্রভাত", "Ctg-9A", 40, "CoEducation"))).Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        // 3. Create 2 students and enroll them in 2026
        var stuPromote = await (await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branch1Id, wingId, "Farhan Sadik", "ফারহান সাদিক", new DateOnly(2012, 4, 12), "Male", "A+", "Islam",
            "Uttara", "উত্তরা", "+8801715000001", "20129999000010001", null, alloc1.StudentCode))).Content.ReadFromJsonAsync<StudentProfileDto>();

        var stuGrad = await (await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branch1Id, wingId, "Maliha Rahman", "মালিহা রহমান", new DateOnly(2010, 8, 22), "Female", "B+", "Islam",
            "Banani", "বনানী", "+8801715000002", "20109999000010002", null, "BIA-DHKU-26-0002"))).Content.ReadFromJsonAsync<StudentProfileDto>();

        await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
            stuPromote!.StudentId, setup2026!.SessionId, setup2026.ClassId, setup2026.SectionId, null, 1, []));
        await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
            stuGrad!.StudentId, setup2026.SessionId, setup2026.ClassId, setup2026.SectionId, null, 2, []));

        // 4. Bulk Session Rollover (Promote + Graduate) + Idempotent Replay
        var rolloverReq = new ExecuteSessionRolloverRequest(
            branch1Id, setup2026.SessionId, setup2027A!.SessionId, "rollover-2026-2027",
            [
                new PromotionStudentDecision(stuPromote.StudentId, "Promote", setup2027A.ClassId, setup2027A.SectionId, null),
                new PromotionStudentDecision(stuGrad.StudentId, "Graduate", null, null, null)
            ]);
        var rolloverRes = await (await client.PostAsJsonAsync("/api/v1/lifecycle/promotions/rollover", rolloverReq))
            .Content.ReadFromJsonAsync<PromotionBatchResultDto>();
        Assert.False(rolloverRes!.IsIdempotentReplay);
        Assert.Equal(1, rolloverRes.PromotedCount);
        Assert.Equal(1, rolloverRes.GraduatedCount);

        var rolloverReplay = await (await client.PostAsJsonAsync("/api/v1/lifecycle/promotions/rollover", rolloverReq))
            .Content.ReadFromJsonAsync<PromotionBatchResultDto>();
        Assert.True(rolloverReplay!.IsIdempotentReplay);
        Assert.Equal(rolloverRes.BatchId, rolloverReplay.BatchId);

        // 5. Section Transfer (9-A -> 9-B) + Cross-Branch Transfer (DHKU -> CTGA)
        var secTr = await (await client.PostAsJsonAsync("/api/v1/lifecycle/transfers/section",
            new SectionTransferRequest(stuPromote.StudentId, setup2027A.SessionId, setup2027B!.SectionId, "Elective timetable fit")))
            .Content.ReadFromJsonAsync<StudentTransferResultDto>();
        Assert.Equal("Section", secTr!.TransferType);
        Assert.Equal(setup2027B.SectionId, secTr.ToSectionId);

        var brTr = await (await client.PostAsJsonAsync("/api/v1/lifecycle/transfers/branch",
            new BranchTransferRequest(stuPromote.StudentId, branch2.Id, setupCtg!.SessionId, setupCtg.ClassId, setupCtg.SectionId, "Family relocated to Chattogram")))
            .Content.ReadFromJsonAsync<StudentTransferResultDto>();
        Assert.Equal("Branch", brTr!.TransferType);
        Assert.Equal(branch2.Id, brTr.ToBranchId);

        // 6. TC Clearance Gate: blocked on unpaid dues (409), succeeds once cleared
        var blockedTc = await client.PostAsJsonAsync("/api/v1/lifecycle/tc-withdrawal",
            new IssueTcWithdrawalRequest(stuPromote.StudentId, "Transferred", "Leaving school", 2500m, true, true, null));
        Assert.Equal(HttpStatusCode.Conflict, blockedTc.StatusCode);

        var issuedTc = await (await client.PostAsJsonAsync("/api/v1/lifecycle/tc-withdrawal",
            new IssueTcWithdrawalRequest(stuPromote.StudentId, "Transferred", "Leaving school", 0m, true, true, null)))
            .Content.ReadFromJsonAsync<TcWithdrawalDto>();
        Assert.StartsWith("TC-CTGA-", issuedTc!.TcNumber);

        // 7. Duplicate Person Detector catches BCN match
        var dupScan = await (await client.PostAsJsonAsync("/api/v1/lifecycle/duplicates/scan",
            new DuplicateScanRequest("Farhan S.", new DateOnly(2012, 4, 13), "+8801700000000", "20129999000010001")))
            .Content.ReadFromJsonAsync<List<DuplicatePersonMatchDto>>();
        Assert.Single(dupScan!);
        Assert.Equal(100, dupScan![0].ConfidencePercent);

        // 8. Excel/CSV Importer: Dry-Run finds 1 valid Bangla row, 1 existing DB dup, 1 in-file dup, 1 invalid row
        var csv = "name_en,name_bn,date_of_birth,gender,blood_group,religion,address_en,address_bn,phone_e164,birth_reg_no\n" +
                  "Nabila Chowdhury,নাবিলা চৌধুরী,2014-06-05,Female,AB+,Islam,Mirpur,মিরপুর,+8801718000001,20148888000000001\n" +
                  "Nabila Chowdhury,নাবিলা চৌধুরী,2014-06-05,Female,AB+,Islam,Mirpur,মিরপুর,+8801718000001,20148888000000001\n" +
                  "Farhan Sadik,ফারহান সাদিক,2012-04-12,Male,A+,Islam,Uttara,উত্তরা,+8801715000001,20129999000010001\n" +
                  "Bad Row,ভুল সারি,not-a-date,Male,O+,Islam,Dhaka,ঢাকা,+8801718000009,";

        var dryRun = await (await client.PostAsJsonAsync("/api/v1/lifecycle/import/dry-run",
            new BulkImportStudentsRequest(branch1Id, wingId, "batch-2026-csv-1", csv)))
            .Content.ReadFromJsonAsync<BulkImportResultDto>();
        Assert.Equal("DryRun", dryRun!.Mode);
        Assert.Equal(4, dryRun.TotalRows);
        Assert.Equal(1, dryRun.ValidRows);
        Assert.Equal(2, dryRun.DuplicateRows);
        Assert.Equal(1, dryRun.InvalidRows);
        Assert.Equal(0, dryRun.ImportedCount);

        // Commit Import writes strictly 1 student + replays idempotently
        var commit1 = await (await client.PostAsJsonAsync("/api/v1/lifecycle/import/commit",
            new BulkImportStudentsRequest(branch1Id, wingId, "batch-2026-csv-1", csv)))
            .Content.ReadFromJsonAsync<BulkImportResultDto>();
        Assert.Equal("Committed", commit1!.Mode);
        Assert.False(commit1.IsIdempotentReplay);
        Assert.Equal(1, commit1.ImportedCount);

        var commitReplay = await (await client.PostAsJsonAsync("/api/v1/lifecycle/import/commit",
            new BulkImportStudentsRequest(branch1Id, wingId, "batch-2026-csv-1", csv)))
            .Content.ReadFromJsonAsync<BulkImportResultDto>();
        Assert.True(commitReplay!.IsIdempotentReplay);
        Assert.Equal(commit1.BatchId, commitReplay.BatchId);
        Assert.Equal(1, commitReplay.ImportedCount);

        await using var conn = new NpgsqlConnection(fixture.ConnectionString);
        await conn.OpenAsync();
        await using var countStudents = new NpgsqlCommand("SELECT COUNT(*) FROM people.students;", conn);
        Assert.Equal(3L, (long)(await countStudents.ExecuteScalarAsync())!); // 2 created manually + 1 imported
    }
}
