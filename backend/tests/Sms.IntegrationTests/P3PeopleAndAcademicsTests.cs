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
using Sms.Contracts.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P3IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p3_integration")
            .WithUsername("sms_p3")
            .WithPassword("sms_p3_pwd")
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

public sealed class P3PeopleAndAcademicsTests(P3IsolatedPostgresFixture fixture)
    : IClassFixture<P3IsolatedPostgresFixture>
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
    public async Task P3_People_Guardians_FileUpload_Enrollment_And_Class9To12GroupChange_EndToEnd()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var totp = new Rfc6238TotpService();

        var bootRes = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Ideal Model School & College", "আইডিয়াল মডেল স্কুল", "108234", "Hybrid",
            "BV", "Bangla Version", "বাংলা ভার্সন",
            "DHKU", "Uttara", "উত্তরা",
            "sa_p3", "sa_p3@school.edu.bd", "+8801711000010", "SuperStrongPassword#1", "VaultMasterSecret#99",
            "owner_p3", "owner_p3@school.edu.bd", "+8801711000011", "OwnerStrongPassword#1"));
        var boot = await bootRes.Content.ReadFromJsonAsync<BootstrapResponse>();
        Assert.NotNull(boot);

        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("sa_p3", "SuperStrongPassword#1", "MobileJwt"))).Content.ReadFromJsonAsync<LoginResponse>();
        var tokens = await (await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totp.ComputeCurrentCode(boot.SuperAdminTotpSecretBase32))))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);

        var cp = await client.GetFromJsonAsync<SuperAdminControlPlaneDto>("/api/v1/superadmin/control-plane");
        var wingId = cp!.Wings[0].Id;
        var branchId = boot.InitialBranchId;

        // 1. Create Student with sensitive BCN (encrypted at rest) & check duplicate blind-hash rejection
        var stuRes = await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Nusrat Jahan", "নুসরাত জাহান", new DateOnly(2010, 5, 14),
            "Female", "O+", "Islam", "House 12, Uttara", "বাড়ি ১২, উত্তরা",
            "+8801712345678", "20101234567890123", null, "STU-2026-0001"));
        Assert.Equal(HttpStatusCode.OK, stuRes.StatusCode);
        var student = await stuRes.Content.ReadFromJsonAsync<StudentProfileDto>();
        Assert.NotNull(student);

        // Verify plaintext BCN is NOT stored in PostgreSQL
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var rawCmd = new NpgsqlCommand(
                "SELECT encode(birth_reg_encrypted, 'escape') FROM people.persons WHERE id = @pid;", conn);
            rawCmd.Parameters.AddWithValue("pid", student.PersonId);
            var rawText = (await rawCmd.ExecuteScalarAsync()) as string ?? "";
            Assert.DoesNotContain("20101234567890123", rawText);
        }

        // Duplicate BCN must return 409 Conflict
        var dupStuRes = await client.PostAsJsonAsync("/api/v1/people/students", new CreateStudentRequest(
            branchId, wingId, "Duplicate", "ডুপ্লিকেট", new DateOnly(2010, 5, 14),
            "Female", "O+", "Islam", "Uttara", "উত্তরা",
            "+8801712345679", "20101234567890123", null, "STU-2026-0002"));
        Assert.Equal(HttpStatusCode.Conflict, dupStuRes.StatusCode);

        // 2. Link Father & Mother -> 3rd guardian rejected -> LegalGuardian replacement succeeds -> Flag update audited
        var g1 = await (await client.PostAsJsonAsync($"/api/v1/people/students/{student.StudentId}/guardians",
            new LinkGuardianRequest("Kamal Uddin", "কামাল উদ্দিন", new DateOnly(1980, 1, 1), "Male", "Uttara", "উত্তরা", "+8801700000101", "1980123456789", "Father", false, null)))
            .Content.ReadFromJsonAsync<GuardianLinkDto>();
        var g2 = await (await client.PostAsJsonAsync($"/api/v1/people/students/{student.StudentId}/guardians",
            new LinkGuardianRequest("Salma Begum", "সালমা বেগম", new DateOnly(1985, 2, 2), "Female", "Uttara", "উত্তরা", "+8801700000102", "1985123456789", "Mother", false, null)))
            .Content.ReadFromJsonAsync<GuardianLinkDto>();

        var g3Res = await client.PostAsJsonAsync($"/api/v1/people/students/{student.StudentId}/guardians",
            new LinkGuardianRequest("Uncle", "চাচা", new DateOnly(1978, 3, 3), "Male", "Uttara", "উত্তরা", "+8801700000103", "1978123456789", "LegalGuardian", true, null));
        Assert.Equal(HttpStatusCode.Conflict, g3Res.StatusCode);

        // LegalGuardian replaces g2
        var gReplace = await client.PostAsJsonAsync($"/api/v1/people/students/{student.StudentId}/guardians",
            new LinkGuardianRequest("Legal Uncle", "আইনগত অভিভাবক", new DateOnly(1978, 3, 3), "Male", "Uttara", "উত্তরা", "+8801700000103", "1978123456789", "LegalGuardian", true, g2!.LinkId));
        Assert.Equal(HttpStatusCode.OK, gReplace.StatusCode);

        var flagUpdate = await client.PutAsJsonAsync($"/api/v1/people/students/{student.StudentId}/guardians/{g1!.LinkId}/flags",
            new UpdateGuardianFlagsRequest(true, true, false, true, false, "Custody order restricts fee portal"));
        Assert.Equal(HttpStatusCode.OK, flagUpdate.StatusCode);
        var updatedFlagDto = await flagUpdate.Content.ReadFromJsonAsync<GuardianLinkDto>();
        Assert.False(updatedFlagDto!.SeeFeesAndPay);

        // 3. SEC_012: Magic-byte upload check blocks disguised .exe and accepts real PNG
        using (var badForm = new MultipartFormDataContent())
        {
            badForm.Add(new StringContent(branchId.ToString()), "branchId");
            badForm.Add(new StringContent(student.PersonId.ToString()), "personId");
            badForm.Add(new StringContent("Photo"), "documentType");
            badForm.Add(new ByteArrayContent([0x4D, 0x5A, 0x90, 0x00, 0x03]), "file", "malware.jpg");
            var badUpload = await client.PostAsync("/api/v1/people/documents", badForm);
            Assert.Equal(HttpStatusCode.BadRequest, badUpload.StatusCode);
        }

        using (var goodForm = new MultipartFormDataContent())
        {
            goodForm.Add(new StringContent(branchId.ToString()), "branchId");
            goodForm.Add(new StringContent(student.PersonId.ToString()), "personId");
            goodForm.Add(new StringContent("Photo"), "documentType");
            goodForm.Add(new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]), "file", "avatar.png");
            var goodUpload = await client.PostAsync("/api/v1/people/documents", goodForm);
            Assert.Equal(HttpStatusCode.OK, goodUpload.StatusCode);
        }

        // 4. Academics Setup, Single Active Enrollment & Class 9-12 Group Change (Science -> Humanities)
        var setupSci = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "শিক্ষাবর্ষ ২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS09", "Class 9", "নবম শ্রেণি", 9,
            "MORN", "Morning", "প্রভাত", "Science-A", 40, "CoEducation")))
            .Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var setupHum = await (await client.PostAsJsonAsync("/api/v1/academics/setup", new CreateAcademicSetupRequest(
            branchId, wingId, "2026", "Session 2026", "শিক্ষাবর্ষ ২০২৬",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31),
            "CLS09", "Class 9", "নবম শ্রেণি", 9,
            "MORN", "Morning", "প্রভাত", "Humanities-A", 40, "CoEducation")))
            .Content.ReadFromJsonAsync<AcademicSetupResultDto>();

        var subBangla = await (await client.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("BAN1", "Bangla 1st", "বাংলা ১ম", "FirstPaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();
        var subPhysics = await (await client.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("PHY1", "Physics 1st", "পদার্থবিজ্ঞান ১ম", "FirstPaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();
        var subHistory = await (await client.PostAsJsonAsync("/api/v1/academics/subjects",
            new CreateSubjectRequest("HIS1", "History", "ইতিহাস", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<SubjectDto>();

        var sciGroupId = (await (await client.PostAsJsonAsync("/api/v1/academics/subject-groups",
            new CreateSubjectRequest("SCI", "Science", "বিজ্ঞান", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<Dictionary<string, Guid>>())!["id"];
        var humGroupId = (await (await client.PostAsJsonAsync("/api/v1/academics/subject-groups",
            new CreateSubjectRequest("HUM", "Humanities", "মানবিক", "SinglePaper", "NumericMarks"))).Content.ReadFromJsonAsync<Dictionary<string, Guid>>())!["id"];

        var enrRes = await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
            student.StudentId, setupSci!.SessionId, setupSci.ClassId, setupSci.SectionId, sciGroupId, 1,
            [new SubjectSelectionItem(subBangla!.Id, "Compulsory"), new SubjectSelectionItem(subPhysics!.Id, "GroupCompulsory")]));
        Assert.Equal(HttpStatusCode.OK, enrRes.StatusCode);
        var enrollment = await enrRes.Content.ReadFromJsonAsync<EnrollmentDto>();

        // Duplicate active enrollment in same session must fail (409)
        var dupEnrRes = await client.PostAsJsonAsync("/api/v1/academics/enrollments", new CreateEnrollmentRequest(
            student.StudentId, setupSci.SessionId, setupSci.ClassId, setupHum!.SectionId, humGroupId, 2, []));
        Assert.Equal(HttpStatusCode.Conflict, dupEnrRes.StatusCode);

        // Execute Group Change Science -> Humanities within 60-day window
        var switchRes = await client.PostAsJsonAsync($"/api/v1/academics/enrollments/{enrollment!.EnrollmentId}/group-change",
            new ExecuteGroupChangeRequest(
                humGroupId, setupHum.SectionId, new DateOnly(2026, 2, 10),
                "Student prefers Humanities stream", false, false,
                [new SubjectSelectionItem(subHistory!.Id, "GroupCompulsory")]));
        Assert.Equal(HttpStatusCode.OK, switchRes.StatusCode);
        var switched = await switchRes.Content.ReadFromJsonAsync<EnrollmentDto>();
        Assert.Equal(humGroupId, switched!.SubjectGroupId);
        Assert.Contains(switched.Subjects, s => s.SubjectId == subBangla.Id && s.IsActive);
        Assert.Contains(switched.Subjects, s => s.SubjectId == subPhysics.Id && !s.IsActive);
        Assert.Contains(switched.Subjects, s => s.SubjectId == subHistory.Id && s.IsActive);
    }
}
