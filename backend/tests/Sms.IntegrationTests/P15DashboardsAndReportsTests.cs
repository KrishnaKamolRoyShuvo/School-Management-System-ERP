using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Sms.Contracts.Admin;
using Sms.Contracts.Foundation;
using Sms.Contracts.Reports;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.IntegrationTests;

public sealed class P15IsolatedPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p15")
            .WithUsername("sms_p15")
            .WithPassword("sms_p15_pwd")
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

public sealed class P15DashboardsAndReportsTests(P15IsolatedPostgresFixture fixture)
    : IClassFixture<P15IsolatedPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<SmsDbContext>>();
                services.AddDbContext<SmsDbContext>(opt => opt.UseNpgsql(fixture.ConnectionString));
            });
        });
    }

    private async Task<string> LoginWithDecryptedTotpAsync(
        HttpClient client,
        string username,
        string password,
        AesGcmFieldEncryptionService enc)
    {
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, password, "MobileJwt"));
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();

        string totpSecret;
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT totp_secret_encrypted FROM security.user_accounts WHERE username = @u;", conn);
            cmd.Parameters.AddWithValue("u", username);
            var cipher = (byte[])(await cmd.ExecuteScalarAsync())!;
            totpSecret = enc.Decrypt(cipher);
        }

        var code = new Rfc6238TotpService().ComputeCurrentCode(totpSecret);
        var twoFa = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, code));
        twoFa.EnsureSuccessStatusCode();
        var tokenResp = await twoFa.Content.ReadFromJsonAsync<LoginResponse>();
        return tokenResp!.AccessToken!;
    }

    [Fact]
    public async Task Dashboards_ConsolidatedLedger_SafeCsvAndBilingualPdf_EnforceRbacAndAccuracy()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();

        var bootstrapResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka Executive School", "ঢাকা এক্সিকিউটিভ স্কুল", "108915",
            "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
            "DHKP", "Dhanmondi", "ধানমন্ডি",
            "p15superadmin", "p15sa@school.edu.bd", "+8801715000001",
            "StrongPass#2026!", "VaultMasterPass#2026!",
            "p15owner", "p15owner@school.edu.bd", "+8801715000002",
            "OwnerPass#2026!"));
        bootstrapResp.EnsureSuccessStatusCode();
        var boot = await bootstrapResp.Content.ReadFromJsonAsync<BootstrapResponse>();

        var adminToken = await LoginWithDecryptedTotpAsync(client, "p15superadmin", "StrongPass#2026!", enc);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Seed realistic operational + financial records in PG16 (including a CSV-injection account name)
        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();

            Guid wingId;
            await using (var cmd = new NpgsqlCommand("SELECT id FROM core.academic_wings WHERE institution_id = @inst LIMIT 1;", conn))
            {
                cmd.Parameters.AddWithValue("inst", boot!.InstitutionId);
                wingId = (Guid)(await cmd.ExecuteScalarAsync())!;
            }

            Guid actorId;
            await using (var cmd = new NpgsqlCommand("SELECT id FROM security.user_accounts WHERE username = 'p15superadmin' LIMIT 1;", conn))
            {
                actorId = (Guid)(await cmd.ExecuteScalarAsync())!;
            }

            var academicSessionId = Guid.CreateVersion7();
            var classId = Guid.CreateVersion7();
            var shiftId = Guid.CreateVersion7();
            var sectionId = Guid.CreateVersion7();
            var personId = Guid.CreateVersion7();
            var studentId = Guid.CreateVersion7();
            var enrollmentId = Guid.CreateVersion7();
            var attSessionId = Guid.CreateVersion7();
            var scheduleId = Guid.CreateVersion7();
            var cashAccId = Guid.CreateVersion7();
            var incomeAccId = Guid.CreateVersion7();
            var journalEntryId = Guid.CreateVersion7();
            var nodeId = Guid.CreateVersion7();

            await using var cmdSeed = new NpgsqlCommand("""
                INSERT INTO academics.academic_sessions (id, institution_id, wing_id, code, name_en, name_bn, start_date, end_date, is_active, is_closed)
                VALUES (@academicSessionId, @instId, @wingId, '2026', '2026', '২০২৬', '2026-01-01', '2026-12-31', TRUE, FALSE);

                INSERT INTO academics.academic_classes (id, institution_id, code, name_en, name_bn, sort_order)
                VALUES (@classId, @instId, 'CLS10', 'Class 10', 'দশম শ্রেণি', 10);

                INSERT INTO academics.shifts (id, institution_id, branch_id, code, name_en, name_bn, start_time, end_time)
                VALUES (@shiftId, @instId, @branchId, 'MORN', 'Morning', 'প্রভাতি', '08:00', '13:00');

                INSERT INTO academics.sections (id, institution_id, branch_id, wing_id, academic_session_id, class_id, shift_id, name, capacity)
                VALUES (@sectionId, @instId, @branchId, @wingId, @academicSessionId, @classId, @shiftId, 'Section A', 40);

                INSERT INTO people.persons (id, institution_id, name_en, name_bn, date_of_birth, gender, address_en, address_bn, phone_e164)
                VALUES (@personId, @instId, 'Nadia Rahman', 'নাদিয়া রহমান', '2011-05-10', 'Female', 'Dhanmondi', 'ধানমন্ডি', '+8801715000011');

                INSERT INTO people.students (id, institution_id, branch_id, wing_id, person_id, student_code, status, origin_node_id)
                VALUES (@studentId, @instId, @branchId, @wingId, @personId, 'STU-P15-01', 'Active', @nodeId);

                INSERT INTO academics.enrollments (id, institution_id, branch_id, wing_id, student_id, academic_session_id, class_id, section_id, roll_number, status, origin_node_id)
                VALUES (@enrollmentId, @instId, @branchId, @wingId, @studentId, @academicSessionId, @classId, @sectionId, 1, 'Active', @nodeId);

                INSERT INTO attendance.student_attendance_sessions (id, institution_id, branch_id, academic_session_id, section_id, attendance_date, mode, taken_by_user_id, origin_node_id)
                VALUES (@attSessionId, @instId, @branchId, @academicSessionId, @sectionId, '2026-03-01', 'Daily', @actorId, @nodeId);

                INSERT INTO attendance.student_attendance_records (id, session_id, institution_id, branch_id, student_id, status, original_status)
                VALUES (gen_random_uuid(), @attSessionId, @instId, @branchId, @studentId, 'Present', 'Present');

                INSERT INTO finance.student_fee_schedules (id, institution_id, branch_id, enrollment_id, cohort_code, fee_type, billing_year_month, net_amount, paid_amount, status)
                VALUES (@scheduleId, @instId, @branchId, @enrollmentId, 'COH-2026', 'MONTHLY_TUITION', '2026-03', 5000.00, 3500.00, 'PARTIALLY_PAID');

                INSERT INTO finance.accounts (id, institution_id, code, name_en, name_bn, account_type)
                VALUES
                    (@cashAccId, @instId, '1100', 'Cash at Bank', 'ব্যাংক নগদ', 'Asset'),
                    (@incomeAccId, @instId, '4100', '=SUM(A1:A2) Tuition', 'টিউশন আয়', 'Income');

                INSERT INTO finance.journal_entries (id, institution_id, branch_id, reference_code, reference_serial, source_type, source_id, business_date, status, posted_by)
                VALUES (@journalEntryId, @instId, @branchId, 'DHKP', 9001, 'FEE_COLLECTION', @scheduleId, '2026-03-01', 'POSTED', @actorId);

                INSERT INTO finance.journal_lines (id, journal_entry_id, institution_id, branch_id, account_id, debit, credit)
                VALUES
                    (gen_random_uuid(), @journalEntryId, @instId, @branchId, @cashAccId, 3500.00, 0.00),
                    (gen_random_uuid(), @journalEntryId, @instId, @branchId, @incomeAccId, 0.00, 3500.00);
                """, conn);
            cmdSeed.Parameters.AddWithValue("academicSessionId", academicSessionId);
            cmdSeed.Parameters.AddWithValue("instId", boot.InstitutionId);
            cmdSeed.Parameters.AddWithValue("wingId", wingId);
            cmdSeed.Parameters.AddWithValue("classId", classId);
            cmdSeed.Parameters.AddWithValue("shiftId", shiftId);
            cmdSeed.Parameters.AddWithValue("sectionId", sectionId);
            cmdSeed.Parameters.AddWithValue("branchId", boot.InitialBranchId);
            cmdSeed.Parameters.AddWithValue("personId", personId);
            cmdSeed.Parameters.AddWithValue("studentId", studentId);
            cmdSeed.Parameters.AddWithValue("enrollmentId", enrollmentId);
            cmdSeed.Parameters.AddWithValue("attSessionId", attSessionId);
            cmdSeed.Parameters.AddWithValue("scheduleId", scheduleId);
            cmdSeed.Parameters.AddWithValue("cashAccId", cashAccId);
            cmdSeed.Parameters.AddWithValue("incomeAccId", incomeAccId);
            cmdSeed.Parameters.AddWithValue("journalEntryId", journalEntryId);
            cmdSeed.Parameters.AddWithValue("actorId", actorId);
            cmdSeed.Parameters.AddWithValue("nodeId", nodeId);
            await cmdSeed.ExecuteNonQueryAsync();
        }

        // 1. Dashboard endpoint returns live aggregated KPIs
        var dashResp = await client.GetAsync("/api/v1/reports/dashboard");
        Assert.True(dashResp.IsSuccessStatusCode, $"Status {(int)dashResp.StatusCode}: {await dashResp.Content.ReadAsStringAsync()}");
        var dash = await dashResp.Content.ReadFromJsonAsync<ExecutiveDashboardDto>();
        Assert.NotNull(dash);
        Assert.True(dash!.Occupancy.TotalCapacity >= 40);
        Assert.True(dash.Occupancy.ActiveEnrolled >= 1);
        Assert.True(dash.Attendance.PresentCount >= 1);
        Assert.Equal(100m, dash.Attendance.AttendanceRatePercent);
        Assert.True(dash.Collection.TotalBilled >= 5000m);
        Assert.True(dash.Collection.TotalCollected >= 3500m);
        Assert.True(dash.Collection.TotalDue >= 1500m);
        Assert.True(dash.IncomeExpense.TotalIncome >= 3500m);

        // 2. Consolidated ledger is balanced
        var ledgerResp = await client.GetAsync("/api/v1/reports/ledger");
        ledgerResp.EnsureSuccessStatusCode();
        var ledger = await ledgerResp.Content.ReadFromJsonAsync<ConsolidatedLedgerReportDto>();
        Assert.NotNull(ledger);
        Assert.True(ledger!.IsBalanced);
        Assert.Equal(ledger.TotalDebit, ledger.TotalCredit);
        Assert.True(ledger.Lines.Count >= 2);

        // 3. CSV export neutralizes formula injection (=SUM(A1:A2) -> '=SUM(A1:A2))
        var csvResp = await client.GetAsync("/api/v1/reports/ledger.csv");
        csvResp.EnsureSuccessStatusCode();
        Assert.Equal("text/csv", csvResp.Content.Headers.ContentType?.MediaType);
        var csvText = Encoding.UTF8.GetString(await csvResp.Content.ReadAsByteArrayAsync());
        Assert.Contains("'=SUM(A1:A2) Tuition", csvText);

        // 4. Bilingual PDF export returns valid %PDF- bytes
        var pdfResp = await client.GetAsync("/api/v1/reports/executive.pdf");
        pdfResp.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 500);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));

        // 5. STUDENT role is strictly blocked (403 Forbidden) from reports & exports
        var createStudentUserResp = await client.PostAsJsonAsync("/api/v1/admin/users", new CreateBasicAdminUserRequest(
            boot.InitialBranchId, "p15student", "p15student@school.edu.bd", "+8801715000099",
            "Student User", "শিক্ষার্থী", "StudentPass#2026!", "STUDENT"));
        createStudentUserResp.EnsureSuccessStatusCode();

        var studentToken = await LoginWithDecryptedTotpAsync(client, "p15student", "StudentPass#2026!", enc);
        using var studentClient = factory.CreateClient();
        studentClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync("/api/v1/reports/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync("/api/v1/reports/ledger")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync("/api/v1/reports/ledger.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await studentClient.GetAsync("/api/v1/reports/executive.pdf")).StatusCode);
    }
}
