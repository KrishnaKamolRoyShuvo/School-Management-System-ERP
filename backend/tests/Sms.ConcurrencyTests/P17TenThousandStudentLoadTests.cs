using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using NpgsqlTypes;
using Sms.Contracts.Foundation;
using Sms.Contracts.Reports;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace Sms.ConcurrencyTests;

public sealed class P17LoadPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("sms_erp_p17_10k")
            .WithUsername("sms_10k")
            .WithPassword("sms_10k_pwd")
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

public sealed class P17TenThousandStudentLoadTests(P17LoadPostgresFixture fixture)
    : IClassFixture<P17LoadPostgresFixture>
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
    public async Task LOAD_10000Students_ExactDashboardMetrics_And_60ConcurrentMixedReads_Sub500msP95()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var enc = factory.Services.GetRequiredService<AesGcmFieldEncryptionService>();

        var bootResp = await client.PostAsJsonAsync("/api/v1/bootstrap", new BootstrapRequest(
            "Dhaka 10K Scale School", "ঢাকা ১০কে স্কেল স্কুল", "108918",
            "Hybrid", "MAIN", "Main Wing", "মূল শাখা",
            "DHKA", "Main Branch", "প্রধান শাখা",
            "p17loadadmin", "p17load@school.edu.bd", "+8801718000001",
            "StrongPass#2026!", "VaultMasterPass#2026!",
            "p17loadowner", "p17loadowner@school.edu.bd", "+8801718000002",
            "OwnerPass#2026!"));
        bootResp.EnsureSuccessStatusCode();
        var boot = await bootResp.Content.ReadFromJsonAsync<BootstrapResponse>();

        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest("p17loadadmin", "StrongPass#2026!", "MobileJwt"));
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        var totpCode = new Rfc6238TotpService().ComputeCurrentCode(boot!.SuperAdminTotpSecretBase32);
        var verifyResp = await client.PostAsJsonAsync("/api/v1/auth/2fa/verify",
            new VerifyTwoFactorRequest(login!.PendingSessionId!.Value, totpCode));
        verifyResp.EnsureSuccessStatusCode();
        var token = (await verifyResp.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        const int studentCount = 10_000;
        const int sectionCount = 200; // 200 * 50 capacity = 10,000 seats

        await using (var conn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await conn.OpenAsync();

            Guid wingId;
            await using (var cmd = new NpgsqlCommand("SELECT id FROM core.academic_wings WHERE institution_id = @inst LIMIT 1;", conn))
            {
                cmd.Parameters.AddWithValue("inst", boot.InstitutionId);
                wingId = (Guid)(await cmd.ExecuteScalarAsync())!;
            }

            Guid actorId;
            await using (var cmd = new NpgsqlCommand("SELECT id FROM security.user_accounts WHERE username = 'p17loadadmin' LIMIT 1;", conn))
            {
                actorId = (Guid)(await cmd.ExecuteScalarAsync())!;
            }

            var sessionId = Guid.CreateVersion7();
            var classId = Guid.CreateVersion7();
            var shiftId = Guid.CreateVersion7();
            var attSessionId = Guid.CreateVersion7();
            var nodeId = Guid.CreateVersion7();

            var sectionIds = Enumerable.Range(0, sectionCount).Select(_ => Guid.CreateVersion7()).ToArray();

            await using (var setupCmd = new NpgsqlCommand("""
                INSERT INTO academics.academic_sessions (id, institution_id, wing_id, code, name_en, name_bn, start_date, end_date, is_active, is_closed)
                VALUES (@sessId, @inst, @wing, '2026', '2026', '২০২৬', '2026-01-01', '2026-12-31', TRUE, FALSE);

                INSERT INTO academics.academic_classes (id, institution_id, code, name_en, name_bn, sort_order)
                VALUES (@clsId, @inst, 'CLS10', 'Class 10', 'দশম শ্রেণি', 10);

                INSERT INTO academics.shifts (id, institution_id, branch_id, code, name_en, name_bn, start_time, end_time)
                VALUES (@shId, @inst, @branch, 'MORN', 'Morning', 'প্রভাতি', '08:00', '13:00');
                """, conn))
            {
                setupCmd.Parameters.AddWithValue("sessId", sessionId);
                setupCmd.Parameters.AddWithValue("inst", boot.InstitutionId);
                setupCmd.Parameters.AddWithValue("wing", wingId);
                setupCmd.Parameters.AddWithValue("clsId", classId);
                setupCmd.Parameters.AddWithValue("shId", shiftId);
                setupCmd.Parameters.AddWithValue("branch", boot.InitialBranchId);
                await setupCmd.ExecuteNonQueryAsync();
            }

            await using (var secWriter = await conn.BeginBinaryImportAsync(
                "COPY academics.sections (id, institution_id, branch_id, wing_id, academic_session_id, class_id, shift_id, name, capacity) FROM STDIN (FORMAT BINARY)"))
            {
                for (var s = 0; s < sectionCount; s++)
                {
                    await secWriter.StartRowAsync();
                    await secWriter.WriteAsync(sectionIds[s], NpgsqlDbType.Uuid);
                    await secWriter.WriteAsync(boot.InstitutionId, NpgsqlDbType.Uuid);
                    await secWriter.WriteAsync(boot.InitialBranchId, NpgsqlDbType.Uuid);
                    await secWriter.WriteAsync(wingId, NpgsqlDbType.Uuid);
                    await secWriter.WriteAsync(sessionId, NpgsqlDbType.Uuid);
                    await secWriter.WriteAsync(classId, NpgsqlDbType.Uuid);
                    await secWriter.WriteAsync(shiftId, NpgsqlDbType.Uuid);
                    await secWriter.WriteAsync($"Sec-{s + 1:D3}", NpgsqlDbType.Varchar);
                    await secWriter.WriteAsync(50, NpgsqlDbType.Integer);
                }
                await secWriter.CompleteAsync();
            }

            await using (var attSessCmd = new NpgsqlCommand("""
                INSERT INTO attendance.student_attendance_sessions (id, institution_id, branch_id, academic_session_id, section_id, attendance_date, mode, taken_by_user_id, origin_node_id)
                VALUES (@asId, @inst, @branch, @sessId, @secId, '2026-03-01', 'Daily', @actor, @node);
                """, conn))
            {
                attSessCmd.Parameters.AddWithValue("asId", attSessionId);
                attSessCmd.Parameters.AddWithValue("inst", boot.InstitutionId);
                attSessCmd.Parameters.AddWithValue("branch", boot.InitialBranchId);
                attSessCmd.Parameters.AddWithValue("sessId", sessionId);
                attSessCmd.Parameters.AddWithValue("secId", sectionIds[0]);
                attSessCmd.Parameters.AddWithValue("actor", actorId);
                attSessCmd.Parameters.AddWithValue("node", nodeId);
                await attSessCmd.ExecuteNonQueryAsync();
            }

            var personIds = new Guid[studentCount];
            var studentIds = new Guid[studentCount];
            var enrollmentIds = new Guid[studentCount];
            for (var i = 0; i < studentCount; i++)
            {
                personIds[i] = Guid.CreateVersion7();
                studentIds[i] = Guid.CreateVersion7();
                enrollmentIds[i] = Guid.CreateVersion7();
            }

            await using (var pWriter = await conn.BeginBinaryImportAsync(
                "COPY people.persons (id, institution_id, name_en, name_bn, date_of_birth, gender, address_en, address_bn, phone_e164) FROM STDIN (FORMAT BINARY)"))
            {
                var dob = new DateOnly(2012, 1, 15);
                for (var i = 0; i < studentCount; i++)
                {
                    await pWriter.StartRowAsync();
                    await pWriter.WriteAsync(personIds[i], NpgsqlDbType.Uuid);
                    await pWriter.WriteAsync(boot.InstitutionId, NpgsqlDbType.Uuid);
                    await pWriter.WriteAsync($"Student {i + 1:D5}", NpgsqlDbType.Varchar);
                    await pWriter.WriteAsync($"শিক্ষার্থী {i + 1}", NpgsqlDbType.Varchar);
                    await pWriter.WriteAsync(dob, NpgsqlDbType.Date);
                    await pWriter.WriteAsync(i % 2 == 0 ? "Male" : "Female", NpgsqlDbType.Varchar);
                    await pWriter.WriteAsync("Dhaka", NpgsqlDbType.Text);
                    await pWriter.WriteAsync("ঢাকা", NpgsqlDbType.Text);
                    await pWriter.WriteAsync($"+88018{i:D8}", NpgsqlDbType.Varchar);
                }
                await pWriter.CompleteAsync();
            }

            await using (var sWriter = await conn.BeginBinaryImportAsync(
                "COPY people.students (id, institution_id, branch_id, wing_id, person_id, student_code, status, origin_node_id) FROM STDIN (FORMAT BINARY)"))
            {
                for (var i = 0; i < studentCount; i++)
                {
                    await sWriter.StartRowAsync();
                    await sWriter.WriteAsync(studentIds[i], NpgsqlDbType.Uuid);
                    await sWriter.WriteAsync(boot.InstitutionId, NpgsqlDbType.Uuid);
                    await sWriter.WriteAsync(boot.InitialBranchId, NpgsqlDbType.Uuid);
                    await sWriter.WriteAsync(wingId, NpgsqlDbType.Uuid);
                    await sWriter.WriteAsync(personIds[i], NpgsqlDbType.Uuid);
                    await sWriter.WriteAsync($"DHKA-2026-{i + 1:D5}", NpgsqlDbType.Varchar);
                    await sWriter.WriteAsync("Active", NpgsqlDbType.Varchar);
                    await sWriter.WriteAsync(nodeId, NpgsqlDbType.Uuid);
                }
                await sWriter.CompleteAsync();
            }

            await using (var eWriter = await conn.BeginBinaryImportAsync(
                "COPY academics.enrollments (id, institution_id, branch_id, wing_id, student_id, academic_session_id, class_id, section_id, roll_number, status, origin_node_id) FROM STDIN (FORMAT BINARY)"))
            {
                for (var i = 0; i < studentCount; i++)
                {
                    await eWriter.StartRowAsync();
                    await eWriter.WriteAsync(enrollmentIds[i], NpgsqlDbType.Uuid);
                    await eWriter.WriteAsync(boot.InstitutionId, NpgsqlDbType.Uuid);
                    await eWriter.WriteAsync(boot.InitialBranchId, NpgsqlDbType.Uuid);
                    await eWriter.WriteAsync(wingId, NpgsqlDbType.Uuid);
                    await eWriter.WriteAsync(studentIds[i], NpgsqlDbType.Uuid);
                    await eWriter.WriteAsync(sessionId, NpgsqlDbType.Uuid);
                    await eWriter.WriteAsync(classId, NpgsqlDbType.Uuid);
                    await eWriter.WriteAsync(sectionIds[i / 50], NpgsqlDbType.Uuid);
                    await eWriter.WriteAsync((i % 50) + 1, NpgsqlDbType.Integer);
                    await eWriter.WriteAsync("Active", NpgsqlDbType.Varchar);
                    await eWriter.WriteAsync(nodeId, NpgsqlDbType.Uuid);
                }
                await eWriter.CompleteAsync();
            }

            await using (var aWriter = await conn.BeginBinaryImportAsync(
                "COPY attendance.student_attendance_records (id, session_id, institution_id, branch_id, student_id, status, original_status) FROM STDIN (FORMAT BINARY)"))
            {
                for (var i = 0; i < studentCount; i++)
                {
                    await aWriter.StartRowAsync();
                    await aWriter.WriteAsync(Guid.CreateVersion7(), NpgsqlDbType.Uuid);
                    await aWriter.WriteAsync(attSessionId, NpgsqlDbType.Uuid);
                    await aWriter.WriteAsync(boot.InstitutionId, NpgsqlDbType.Uuid);
                    await aWriter.WriteAsync(boot.InitialBranchId, NpgsqlDbType.Uuid);
                    await aWriter.WriteAsync(studentIds[i], NpgsqlDbType.Uuid);
                    await aWriter.WriteAsync("Present", NpgsqlDbType.Varchar);
                    await aWriter.WriteAsync("Present", NpgsqlDbType.Varchar);
                }
                await aWriter.CompleteAsync();
            }

            await using (var fWriter = await conn.BeginBinaryImportAsync(
                "COPY finance.student_fee_schedules (id, institution_id, branch_id, enrollment_id, cohort_code, fee_type, billing_year_month, net_amount, paid_amount, status) FROM STDIN (FORMAT BINARY)"))
            {
                for (var i = 0; i < studentCount; i++)
                {
                    await fWriter.StartRowAsync();
                    await fWriter.WriteAsync(Guid.CreateVersion7(), NpgsqlDbType.Uuid);
                    await fWriter.WriteAsync(boot.InstitutionId, NpgsqlDbType.Uuid);
                    await fWriter.WriteAsync(boot.InitialBranchId, NpgsqlDbType.Uuid);
                    await fWriter.WriteAsync(enrollmentIds[i], NpgsqlDbType.Uuid);
                    await fWriter.WriteAsync("COH-2026", NpgsqlDbType.Varchar);
                    await fWriter.WriteAsync("MONTHLY_TUITION", NpgsqlDbType.Varchar);
                    await fWriter.WriteAsync("2026-03", NpgsqlDbType.Char);
                    await fWriter.WriteAsync(2000.00m, NpgsqlDbType.Numeric);
                    await fWriter.WriteAsync(1500.00m, NpgsqlDbType.Numeric);
                    await fWriter.WriteAsync("PARTIALLY_PAID", NpgsqlDbType.Varchar);
                }
                await fWriter.CompleteAsync();
            }
        }

        // Warm up & verify exact 10,000-student aggregates
        var dash = await client.GetFromJsonAsync<ExecutiveDashboardDto>("/api/v1/reports/dashboard");
        Assert.NotNull(dash);
        Assert.Equal(10_000, dash!.Occupancy.TotalCapacity);
        Assert.Equal(10_000, dash.Occupancy.ActiveEnrolled);
        Assert.Equal(100m, dash.Occupancy.OccupancyPercent);
        Assert.Equal(10_000, dash.Attendance.TotalRecords);
        Assert.Equal(20_000_000m, dash.Collection.TotalBilled);
        Assert.Equal(15_000_000m, dash.Collection.TotalCollected);

        var warmupStudents = await client.GetAsync("/api/v1/people/students");
        warmupStudents.EnsureSuccessStatusCode();

        // Execute 60 concurrent mixed read requests across 15 parallel workers
        string[] paths =
        [
            "/api/v1/reports/dashboard",
            "/api/v1/people/students",
            "/api/v1/help/search?q=fee"
        ];
        const int totalRequests = 60;
        using var throttle = new SemaphoreSlim(15);
        var latenciesMs = new ConcurrentBag<double>();
        var failures = 0;

        var tasks = Enumerable.Range(0, totalRequests).Select(async i =>
        {
            await throttle.WaitAsync();
            try
            {
                var sw = Stopwatch.StartNew();
                var res = await client.GetAsync(paths[i % paths.Length]);
                sw.Stop();
                if (!res.IsSuccessStatusCode)
                    Interlocked.Increment(ref failures);
                else
                    latenciesMs.Add(sw.Elapsed.TotalMilliseconds);
            }
            finally
            {
                throttle.Release();
            }
        });

        await Task.WhenAll(tasks);

        Assert.Equal(0, failures);
        var sorted = latenciesMs.OrderBy(x => x).ToArray();
        var p95Index = (int)Math.Ceiling(sorted.Length * 0.95) - 1;
        var p95Ms = sorted[Math.Clamp(p95Index, 0, sorted.Length - 1)];
        var maxAllowedP95Ms = string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase)
            ? 1500.0
            : 500.0;
        Assert.True(p95Ms < maxAllowedP95Ms, $"Expected 10K-student mixed read p95 < {maxAllowedP95Ms:F0}ms, actual = {p95Ms:F2}ms");
    }
}
