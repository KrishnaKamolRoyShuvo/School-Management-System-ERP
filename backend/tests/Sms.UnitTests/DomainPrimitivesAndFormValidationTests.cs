using Microsoft.Extensions.Configuration;
using Sms.Domain.Common;
using Sms.Domain.Forms;
using Sms.Infrastructure.Persistence;

namespace Sms.UnitTests;

public sealed class DomainPrimitivesAndFormValidationTests
{
    private sealed class SampleEntity(
        Guid institutionId,
        Guid originNodeId,
        DateTimeOffset nowUtc,
        Guid? branchId = null)
        : AuditableSyncEntity(institutionId, originNodeId, nowUtc, branchId);

    [Fact]
    public void FND_UUIDv7_EntitiesGenerateTimeOrderedIdsAndIncrementRowVersion()
    {
        var institutionId = Guid.CreateVersion7();
        var nodeId = Guid.CreateVersion7();
        var start = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

        var first = new SampleEntity(institutionId, nodeId, start);
        var second = new SampleEntity(institutionId, nodeId, start.AddSeconds(1));

        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(1, first.RowVersion);

        var actor = Guid.CreateVersion7();
        first.MarkModified(start.AddMinutes(5), actor);

        Assert.Equal(2, first.RowVersion);
        Assert.Equal(actor, first.UpdatedBy);
    }

    [Fact]
    public void FND_DhakaBusinessClock_MidnightBoundary_EvaluatesCorrectDhakaCalendarDate()
    {
        var clock = new DhakaBusinessClock();

        // 18:15 UTC on Nov 29 is 00:15 AM on Nov 30 in Asia/Dhaka (UTC+6)
        var utcJustAfterDhakaMidnight = new DateTimeOffset(2026, 11, 29, 18, 15, 0, TimeSpan.Zero);
        var businessDate = clock.GetBusinessDate(utcJustAfterDhakaMidnight);

        Assert.Equal(new DateOnly(2026, 11, 30), businessDate);
    }

    [Fact]
    public void FND_OfflineWindow_WarnsAtDayFiveAndLocksMoneyAtDaySeven()
    {
        var clock = new DhakaBusinessClock();
        var now = clock.UtcNow;

        var dayThree = clock.EvaluateOfflineWindow(TopologyMode.Hybrid, now.AddDays(-3));
        Assert.True(dayThree.IsOfflineApplicable);
        Assert.False(dayThree.IsWarningActive);
        Assert.False(dayThree.IsMoneyLocked);
        Assert.InRange(dayThree.RemainingDays, 3, 4);

        var daySix = clock.EvaluateOfflineWindow(TopologyMode.Hybrid, now.AddDays(-5).AddHours(-12));
        Assert.True(daySix.IsWarningActive);
        Assert.False(daySix.IsMoneyLocked);

        var dayEight = clock.EvaluateOfflineWindow(TopologyMode.Hybrid, now.AddDays(-7).AddMinutes(-5));
        Assert.True(dayEight.IsWarningActive);
        Assert.True(dayEight.IsMoneyLocked);
        Assert.Equal(0, dayEight.TotalRemainingSeconds);
    }

    [Fact]
    public void FRM_D041_DynamicFieldValidator_RejectsIncompleteFieldConfigurations()
    {
        // 1. Missing type, Bangla label, scope, bounds, and ledger account on an income field
        var incompleteCurrency = new DynamicFieldDraft(
            LabelEn: "Lab Development Fee",
            LabelBn: "",
            InputType: DynamicInputType.CurrencyAmount,
            IsRequired: true,
            Scope: FieldApplicationScope.Unspecified,
            AccountingNature: FieldAccountingNature.SchoolIncome,
            LedgerAccountId: null,
            MinNumericValue: null,
            MaxNumericValue: null);

        var currencyErrors = DynamicFieldValidator.ValidateCompleteness(incompleteCurrency);
        Assert.Contains(currencyErrors, e => e.Contains("Bangla"));
        Assert.Contains(currencyErrors, e => e.Contains("scope"));
        Assert.Contains(currencyErrors, e => e.Contains("ledger account"));
        Assert.Contains(currencyErrors, e => e.Contains("minimum and maximum"));

        // 2. Dropdown with fewer than 2 distinct choices
        var incompleteDropdown = new DynamicFieldDraft(
            LabelEn: "Transport Zone",
            LabelBn: "পরিবহন জোন",
            InputType: DynamicInputType.SingleSelectDropdown,
            IsRequired: true,
            Scope: FieldApplicationScope.AllFutureTransactions,
            AccountingNature: FieldAccountingNature.InformationalOnly,
            DropdownOptions: ["Zone A", "zone a"]);

        var dropdownErrors = DynamicFieldValidator.ValidateCompleteness(incompleteDropdown);
        Assert.Single(dropdownErrors);
        Assert.Contains("two distinct", dropdownErrors[0]);
    }

    [Fact]
    public void FRM_D041_DynamicFieldValidator_AcceptsCompleteValidDefinitions()
    {
        var validHeldBoardFee = new DynamicFieldDraft(
            LabelEn: "SSC Board Registration Fee",
            LabelBn: "এসএসসি বোর্ড রেজিস্ট্রেশন ফি",
            InputType: DynamicInputType.CurrencyAmount,
            IsRequired: true,
            Scope: FieldApplicationScope.SelectedClasses,
            AccountingNature: FieldAccountingNature.HeldPassThroughLiability,
            LedgerAccountId: Guid.CreateVersion7(),
            MinNumericValue: 500m,
            MaxNumericValue: 5000m);

        Assert.Empty(DynamicFieldValidator.ValidateCompleteness(validHeldBoardFee));
    }

    [Fact]
    public void FND_PostgresConnectionResolver_ParsesCloudUriWithSsl()
    {
        var prev = Environment.GetEnvironmentVariable("DATABASE_URL");
        try
        {
            Environment.SetEnvironmentVariable("DATABASE_URL", null);
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DATABASE_URL"] = "postgresql://sms_admin:secret%40123@ep-cool-host.neon.tech:5432/sms_cloud?sslmode=require"
                })
                .Build();

            var resolved = PostgresConnectionResolver.Resolve(config);
            Assert.Contains("Host=ep-cool-host.neon.tech", resolved);
            Assert.Contains("Database=sms_cloud", resolved);
            Assert.Contains("Username=sms_admin", resolved);
            Assert.Contains("Password=secret@123", resolved);
            Assert.Contains("SSL Mode=Require", resolved);
        }
        finally
        {
            Environment.SetEnvironmentVariable("DATABASE_URL", prev);
        }
    }
}
