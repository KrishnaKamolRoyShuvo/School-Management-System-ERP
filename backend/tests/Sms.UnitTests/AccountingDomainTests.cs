using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Sms.Domain.Accounting;

namespace Sms.UnitTests;

public sealed class AccountingDomainTests
{
    [Fact]
    public void CashClosePolicyEvaluator_DetectsMismatchAndQueuesTwoAlerts()
    {
        var balanced = CashClosePolicyEvaluator.Evaluate(12500m, 12500m);
        Assert.False(balanced.HasMismatch);
        Assert.Equal("ClosedBalanced", balanced.Status);
        Assert.Equal(0, balanced.AlertJobsToEnqueue);

        var shortage = CashClosePolicyEvaluator.Evaluate(12500m, 12000m);
        Assert.True(shortage.HasMismatch);
        Assert.Equal(-500m, shortage.VarianceBdt);
        Assert.Equal("ClosedWithMismatch", shortage.Status);
        Assert.Equal(2, shortage.AlertJobsToEnqueue);
    }

    [Fact]
    public void TwoApproverDeletionGuard_EnforcesDistinctApprovers()
    {
        var req = Guid.CreateVersion7();
        var app1 = Guid.CreateVersion7();
        var app2 = Guid.CreateVersion7();

        Assert.False(TwoApproverDeletionGuard.ValidateApprovalStep("PendingFirstApproval", req, null, req).IsAllowed);
        Assert.True(TwoApproverDeletionGuard.ValidateApprovalStep("PendingFirstApproval", req, null, app1).IsAllowed);
        Assert.False(TwoApproverDeletionGuard.ValidateApprovalStep("PendingSecondApproval", req, app1, app1).IsAllowed);
        Assert.True(TwoApproverDeletionGuard.ValidateApprovalStep("PendingSecondApproval", req, app1, app2).IsAllowed);
    }

    [Property(MaxTest = 100)]
    public Property Property_JournalBalanceValidator_AcceptsBalancedAndRejectsUnbalancedEntries()
    {
        var gen = from amounts in Gen.NonEmptyListOf(Gen.Choose(1, 50000))
                  from delta in Gen.Choose(1, 500)
                  select (Amounts: amounts.Take(6).Select(a => (decimal)a).ToList(), Delta: (decimal)delta);

        return Prop.ForAll(gen.ToArbitrary(), s =>
        {
            var cashAcc = Guid.CreateVersion7();
            var incAcc = Guid.CreateVersion7();
            var total = s.Amounts.Sum();

            var balancedLines = new List<JournalLineDraft> { new(cashAcc, total, 0m) };
            balancedLines.AddRange(s.Amounts.Select(a => new JournalLineDraft(incAcc, 0m, a)));

            var unbalancedLines = new List<JournalLineDraft> { new(cashAcc, total + s.Delta, 0m) };
            unbalancedLines.AddRange(s.Amounts.Select(a => new JournalLineDraft(incAcc, 0m, a)));

            var ok = JournalBalanceValidator.Validate(balancedLines);
            var bad = JournalBalanceValidator.Validate(unbalancedLines);

            return ok.IsValid && ok.TotalAmount == total && !bad.IsValid;
        });
    }
}
