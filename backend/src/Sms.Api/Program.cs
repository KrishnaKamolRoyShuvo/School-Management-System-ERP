using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Sms.Api.Middleware;
using Sms.Application.Accounting;
using Sms.Application.Admin;
using Sms.Application.Admission;
using Sms.Application.Attendance;
using Sms.Application.Common.Interfaces;
using Sms.Application.Comms;
using Sms.Application.Exams;
using Sms.Application.Fees;
using Sms.Application.Foundation;
using Sms.Application.Health;
using Sms.Application.Hr;
using Sms.Application.Lifecycle;
using Sms.Application.Operations;
using Sms.Application.Ops;
using Sms.Application.People;
using Sms.Application.Reports;
using Sms.Application.Security;
using Sms.Application.Sync;
using Sms.Application.Timetable;
using Sms.Application.Transport;
using Sms.Domain.Common;
using Sms.Infrastructure.Academics;
using Sms.Infrastructure.Accounting;
using Sms.Infrastructure.Admin;
using Sms.Infrastructure.Admission;
using Sms.Infrastructure.Attendance;
using Sms.Infrastructure.Comms;
using Sms.Infrastructure.Exams;
using Sms.Infrastructure.Fees;
using Sms.Infrastructure.Foundation;
using Sms.Infrastructure.Hr;
using Sms.Infrastructure.Lifecycle;
using Sms.Infrastructure.Operations;
using Sms.Infrastructure.Ops;
using Sms.Infrastructure.People;
using Sms.Infrastructure.Persistence;
using Sms.Infrastructure.Portal;
using Sms.Infrastructure.Reports;
using Sms.Infrastructure.Security;
using Sms.Infrastructure.Sync;
using Sms.Infrastructure.Timetable;
using Sms.Infrastructure.Transport;

LoadDotEnvIfPresent();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

var connectionString = PostgresConnectionResolver.Resolve(builder.Configuration);
builder.Services.AddDbContext<SmsDbContext>(options =>
{
    options.UseNpgsql(connectionString);
});

builder.Services.AddSingleton<IBusinessClock, DhakaBusinessClock>();
builder.Services.AddSingleton<INodeConfiguration, EnvironmentNodeConfiguration>();
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<ITotpService, Rfc6238TotpService>();
builder.Services.AddSingleton<AesGcmFieldEncryptionService>();
builder.Services.AddSingleton<IFieldEncryptionService>(sp => sp.GetRequiredService<AesGcmFieldEncryptionService>());
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddScoped<ICurrentUserContext, HttpCurrentUserContext>();
builder.Services.AddScoped<IBootstrapService, FoundationBootstrapService>();
builder.Services.AddScoped<IDevSampleDataSeeder, DevSampleDataSeeder>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IRolePolicyService, RolePolicyService>();
builder.Services.AddScoped<IDemoWorkspaceService, DemoWorkspaceService>();
builder.Services.AddScoped<IRolePortalService, RolePortalService>();
builder.Services.AddScoped<ISuperAdminService, SuperAdminControlPlaneService>();
builder.Services.AddScoped<IHelpSearchService, HelpSearchService>();
builder.Services.AddSingleton<ILicenseCryptoService, EcdsaLicenseCryptoService>();
builder.Services.AddScoped<ISyncService, SyncService>();
builder.Services.AddScoped<ICommsAndPortalService, CommsAndPortalService>();
builder.Services.AddScoped<IReportingService, ReportingService>();
builder.Services.AddScoped<IOpsAndDrService, OpsAndDrService>();
builder.Services.AddScoped<IBasicAdminService, BasicAdminAndLicenseService>();
builder.Services.AddScoped<IPeopleService, PeopleService>();
builder.Services.AddScoped<IAcademicsService, AcademicsService>();
#if !EXCLUDE_ADMISSIONS
builder.Services.AddScoped<IAdmissionService, AdmissionService>();
#endif
#if !EXCLUDE_LIFECYCLE
builder.Services.AddScoped<IStudentLifecycleService, StudentLifecycleService>();
#endif
#if !EXCLUDE_ATTENDANCE
builder.Services.AddScoped<IAttendanceService, AttendanceService>();
#endif
#if !EXCLUDE_EXAMS
builder.Services.AddScoped<IExamService, ExamService>();
#endif
#if !EXCLUDE_TIMETABLE
builder.Services.AddScoped<ITimetableService, TimetableService>();
#endif
#if !EXCLUDE_ACCOUNTING
builder.Services.AddScoped<IAccountingService, AccountingService>();
#endif
#if !EXCLUDE_FEES
builder.Services.AddScoped<IFeeService, FeeService>();
#endif
#if !EXCLUDE_HR_PAYROLL
builder.Services.AddSingleton<IDigitalPayoutProvider, SimulatedDigitalPayoutProvider>();
builder.Services.AddScoped<IHrPayrollService, HrPayrollService>();
#endif
#if !EXCLUDE_TRANSPORT
builder.Services.AddScoped<ITransportService, TransportService>();
#endif
builder.Services.AddScoped<IDatabaseReadinessProbe, PostgresReadinessProbe>();
builder.Services.AddScoped<ISystemHealthService, SystemHealthService>();
builder.Services.AddScoped<ISchoolOperationsService, SchoolOperationsService>();

var allowedOrigins = (builder.Configuration["CORS_ALLOWED_ORIGINS"] ?? "http://localhost:5173,http://127.0.0.1:5173")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var db = scope.ServiceProvider.GetRequiredService<SmsDbContext>();

    const int maxAttempts = 5;
    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        try
        {
            await db.EnsureBoundedSchemasCreatedAsync();
            logger.LogInformation("Verified PostgreSQL bounded schemas on startup.");
            break;
        }
        catch (Exception ex) when (attempt < maxAttempts)
        {
            logger.LogWarning(ex, "PostgreSQL startup check attempt {Attempt}/{Max} failed; retrying in 2s.", attempt, maxAttempts);
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "PostgreSQL unavailable at startup; API started in degraded readiness state.");
        }
    }
}

var forwardedOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedOptions.KnownIPNetworks.Clear();
forwardedOptions.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedOptions);

app.UseMiddleware<ApiExceptionMiddleware>();
app.UseRouting();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors();
app.UseMiddleware<SessionAuthenticationMiddleware>();
app.UseMiddleware<ModuleEntitlementMiddleware>();
app.UseMiddleware<RoleFeaturePolicyMiddleware>();
app.UseMiddleware<MoneyLockMiddleware>();
app.MapControllers();

app.MapGet("/", () => Results.Ok(new
{
    service = "School Management System ERP API",
    version = "v1",
    status = "Online",
    health = new
    {
        live = "/api/v1/health/live",
        ready = "/api/v1/health/ready"
    }
}));

app.Run();

static void LoadDotEnvIfPresent()
{
    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir is not null)
    {
        var candidate = Path.Combine(dir.FullName, ".env.local");
        if (!File.Exists(candidate))
        {
            candidate = Path.Combine(dir.FullName, ".env");
        }

        if (File.Exists(candidate))
        {
            foreach (var rawLine in File.ReadAllLines(candidate))
            {
                var line = rawLine.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                    continue;

                var sepIndex = line.IndexOf('=');
                if (sepIndex <= 0)
                    continue;

                var key = line[..sepIndex].Trim();
                var value = line[(sepIndex + 1)..].Trim().Trim('"', '\'');
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                {
                    Environment.SetEnvironmentVariable(key, value);
                }
            }
            break;
        }

        dir = dir.Parent;
    }
}

public partial class Program;
