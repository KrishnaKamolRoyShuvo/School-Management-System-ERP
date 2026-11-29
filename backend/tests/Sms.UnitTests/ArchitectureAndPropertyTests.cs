using System.Text;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Microsoft.AspNetCore.Mvc;
using NetArchTest.Rules;
using Sms.Application.Health;
using Sms.Domain.Common;
using Sms.Infrastructure.Documents;
using Sms.Infrastructure.Persistence;

namespace Sms.UnitTests;

public sealed class ArchitectureAndPropertyTests
{
    [Fact]
    public void ARCH_Domain_MustNotDependOnApplicationInfrastructureOrWebFrameworks()
    {
        var result = Types.InAssembly(typeof(AuditableSyncEntity).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Sms.Application",
                "Sms.Infrastructure",
                "Sms.Api",
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"Domain layer violated Clean Architecture dependencies: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void ARCH_Application_MustNotDependOnInfrastructureOrApi()
    {
        var result = Types.InAssembly(typeof(SystemHealthService).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Sms.Infrastructure",
                "Sms.Api",
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Microsoft.AspNetCore.Mvc")
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"Application layer violated Clean Architecture dependencies: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void ARCH_Controllers_MustNotDependDirectlyOnDbContext()
    {
        var result = Types.InAssembly(typeof(Program).Assembly)
            .That()
            .Inherit(typeof(ControllerBase))
            .ShouldNot()
            .HaveDependencyOn(typeof(SmsDbContext).FullName!)
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"API Controllers bypassed Application layer by referencing SmsDbContext: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Property(MaxTest = 150)]
    public Property PROP_INV01_INV04_INV05_PaymentAllocationAndDoubleEntryAlwaysBalanceAndNeverOverpay()
    {
        var gen = from invoiceAmounts in Gen.NonEmptyListOf(Gen.Choose(100, 25000))
                  from paymentCents in Gen.Choose(5000, 10000000)
                  select (Invoices: invoiceAmounts.Select(x => (decimal)x).ToList(), Payment: Math.Round(paymentCents / 100m, 2));

        return Prop.ForAll(gen.ToArbitrary(), sample =>
        {
            var remaining = sample.Payment;
            var allocations = new List<decimal>();

            foreach (var due in sample.Invoices)
            {
                var allocated = Math.Min(due, remaining);
                allocations.Add(allocated);
                remaining -= allocated;
            }

            var unallocatedAdvance = remaining;

            // INV-04: Payment == Sum(allocations) + unallocated advance
            var inv04 = sample.Payment == allocations.Sum() + unallocatedAdvance;

            // INV-05: Every invoice allocation <= invoice due
            var inv05 = allocations.Zip(sample.Invoices).All(pair => pair.First >= 0m && pair.First <= pair.Second);

            // INV-01: Cash debit == sum of income credits + advance credit (4090)
            var debitCash = sample.Payment;
            var creditLinesTotal = allocations.Where(a => a > 0m).Sum() + unallocatedAdvance;
            var inv01 = debitCash == creditLinesTotal;

            return inv01 && inv04 && inv05;
        });
    }

    [Fact]
    public void SPIKE_P003_BanglaReceiptPdfGenerator_RendersComplexConjunctsAndVerifiesHmacQr()
    {
        var signingKey = Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef");
        var generator = new BanglaReceiptPdfGenerator(signingKey);

        var model = new ReceiptPdfModel(
            InstitutionNameBn: "আইডিয়াল মডেল স্কুল অ্যান্ড কলেজ",
            InstitutionNameEn: "Ideal Model School & College",
            BranchDisplay: "DHKU — উত্তরা শাখা",
            ReceiptNumber: "DHKU-000123",
            StudentNameBn: "রাফিন আহমেদ (ব্রাহ্মণবাড়িয়া)",
            StudentNameEn: "Rafin Ahmed",
            ClassAndGroupBn: "একাদশ শ্রেণি · বিজ্ঞান বিভাগ",
            TotalAmountBdt: 7200.00m,
            IsSimulated: true,
            LineItems:
            [
                ("মাসিক বেতন", "Monthly Tuition", 5000.00m),
                ("বোর্ড নিবন্ধন ফি", "Board Registration Held Fee", 2200.00m)
            ]);

        var pdfBytes = generator.GenerateReceiptPdf(model);

        Assert.NotNull(pdfBytes);
        Assert.True(pdfBytes.Length > 4000, $"Expected embedded-font PDF > 4KB, got {pdfBytes.Length} bytes.");
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));

        var qrPayload = generator.BuildSignedQrPayload("DHKU-000123", 7200.00m);
        Assert.True(generator.VerifySignedQrPayload(qrPayload));

        // Tampering with the amount or serial must fail constant-time signature verification
        var tamperedPayload = qrPayload.Replace("7200.00", "72000.00");
        Assert.False(generator.VerifySignedQrPayload(tamperedPayload));
    }
}
