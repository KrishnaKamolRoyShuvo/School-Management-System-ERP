using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using QRCoder;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Sms.Contracts.Reports;

namespace Sms.Infrastructure.Documents;

public sealed record ReceiptPdfModel(
    string InstitutionNameBn,
    string InstitutionNameEn,
    string BranchDisplay,
    string ReceiptNumber,
    string StudentNameBn,
    string StudentNameEn,
    string ClassAndGroupBn,
    decimal TotalAmountBdt,
    bool IsSimulated,
    IReadOnlyList<(string HeadBn, string HeadEn, decimal AmountBdt)> LineItems);

public sealed record PayslipPdfModel(
    string InstitutionNameBn,
    string InstitutionNameEn,
    string BranchDisplay,
    string VoucherNumber,
    string EmployeeNameBn,
    string EmployeeNameEn,
    string EmployeeCode,
    string Designation,
    int PayrollYear,
    int PayrollMonth,
    string PaymentMethod,
    decimal FixedAndAllowancesBdt,
    decimal IncentivesBdt,
    decimal DeductionsBdt,
    decimal NetPaidBdt,
    bool IsSimulated);

/// <summary>
/// Renders bilingual (Bangla complex conjuncts + English) PDF receipts with an HMAC-signed
/// offline-verifiable QR code using HarfBuzz/SkiaSharp via QuestPDF and QRCoder (Spike P-003).
/// </summary>
public sealed class BanglaReceiptPdfGenerator
{
    private const string BengaliFontFamily = "Noto Sans Bengali";
    private static int _fontInitialized;
    private readonly byte[] _qrSigningKey;

    public BanglaReceiptPdfGenerator(byte[] qrSigningKey)
    {
        _qrSigningKey = qrSigningKey;
        EnsureFontRegistered();
    }

    public byte[] GenerateReceiptPdf(ReceiptPdfModel model)
    {
        var qrPayload = BuildSignedQrPayload(model.ReceiptNumber, model.TotalAmountBdt);
        var qrPngBytes = RenderQrPng(qrPayload);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A5);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontFamily(BengaliFontFamily).FontSize(10));

                page.Header().Column(col =>
                {
                    if (model.IsSimulated)
                    {
                        col.Item()
                           .Background(Colors.Amber.Lighten4)
                           .Padding(4)
                           .AlignCenter()
                           .Text("SIMULATED — সিমুলেটেড রসিদ (কোনো প্রকৃত অর্থ লেনদেন হয়নি)")
                           .SemiBold()
                           .FontSize(9);
                    }

                    col.Item().PaddingTop(6).Text(model.InstitutionNameBn).Bold().FontSize(14);
                    col.Item().Text($"{model.InstitutionNameEn} · {model.BranchDisplay}").FontSize(9);
                    col.Item().PaddingTop(4).Text($"Receipt No: {model.ReceiptNumber}").Bold();
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Item().Text($"শিক্ষার্থী: {model.StudentNameBn} ({model.StudentNameEn})");
                    col.Item().Text($"শ্রেণি ও বিভাগ: {model.ClassAndGroupBn}");

                    col.Item().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(3);
                            columns.RelativeColumn(1);
                        });

                        table.Header(header =>
                        {
                            header.Cell().BorderBottom(1).PaddingVertical(3).Text("বিবরণ / Fee Head").Bold();
                            header.Cell().BorderBottom(1).PaddingVertical(3).AlignRight().Text("Amount (BDT)").Bold();
                        });

                        foreach (var item in model.LineItems)
                        {
                            table.Cell().PaddingVertical(3).Text($"{item.HeadBn} ({item.HeadEn})");
                            table.Cell().PaddingVertical(3).AlignRight().Text($"{item.AmountBdt:N2}");
                        }

                        table.Cell().BorderTop(1).PaddingTop(4).Text("সর্বমোট পরিশোধিত / Total Paid").Bold();
                        table.Cell().BorderTop(1).PaddingTop(4).AlignRight().Text($"{model.TotalAmountBdt:N2}").Bold();
                    });

                    col.Item().PaddingTop(12).Row(row =>
                    {
                        row.ConstantItem(72).Image(qrPngBytes);
                        row.RelativeItem().PaddingLeft(10).AlignBottom().Text("অধ্যক্ষ / ক্যাশিয়ারের স্বাক্ষর\nAuthorized Verification QR");
                    });
                });
            });
        });

        return document.GeneratePdf();
    }

    public byte[] GeneratePayslipPdf(PayslipPdfModel model)
    {
        var qrPayload = BuildSignedQrPayload($"PAYSLIP|{model.VoucherNumber}", model.NetPaidBdt);
        var qrPngBytes = RenderQrPng(qrPayload);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A5);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontFamily(BengaliFontFamily).FontSize(10));

                page.Header().Column(col =>
                {
                    if (model.IsSimulated)
                    {
                        col.Item()
                           .Background(Colors.Amber.Lighten4)
                           .Padding(4)
                           .AlignCenter()
                           .Text("SIMULATED — সিমুলেটেড ডিজিটাল বেতন রসিদ")
                           .SemiBold()
                           .FontSize(9);
                    }

                    col.Item().PaddingTop(6).Text(model.InstitutionNameBn).Bold().FontSize(14);
                    col.Item().Text($"{model.InstitutionNameEn} · {model.BranchDisplay}").FontSize(9);
                    col.Item().PaddingTop(4).Text($"বেতন ভাউচার / Payslip: {model.VoucherNumber} ({model.PayrollYear}-{model.PayrollMonth:D2})").Bold();
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Item().Text($"কর্মকর্তা/শিক্ষক: {model.EmployeeNameBn} ({model.EmployeeNameEn})");
                    col.Item().Text($"আইডি ও পদবি: {model.EmployeeCode} · {model.Designation} · {model.PaymentMethod}");

                    col.Item().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(3);
                            columns.RelativeColumn(1);
                        });

                        table.Header(header =>
                        {
                            header.Cell().BorderBottom(1).PaddingVertical(3).Text("বিবরণ / Component").Bold();
                            header.Cell().BorderBottom(1).PaddingVertical(3).AlignRight().Text("Amount (BDT)").Bold();
                        });

                        table.Cell().PaddingVertical(3).Text("মূল বেতন ও ভাতা / Fixed Salary & Allowances");
                        table.Cell().PaddingVertical(3).AlignRight().Text($"{model.FixedAndAllowancesBdt:N2}");

                        table.Cell().PaddingVertical(3).Text("ইনসেনটিভ / Incentives");
                        table.Cell().PaddingVertical(3).AlignRight().Text($"{model.IncentivesBdt:N2}");

                        table.Cell().PaddingVertical(3).Text("কর্তন (PF/ঋণ/বিলম্ব) / Deductions");
                        table.Cell().PaddingVertical(3).AlignRight().Text($"-{model.DeductionsBdt:N2}");

                        table.Cell().BorderTop(1).PaddingTop(4).Text("নিট পরিশোধিত / Net Paid").Bold();
                        table.Cell().BorderTop(1).PaddingTop(4).AlignRight().Text($"{model.NetPaidBdt:N2}").Bold();
                    });

                    col.Item().PaddingTop(12).Row(row =>
                    {
                        row.ConstantItem(72).Image(qrPngBytes);
                        row.RelativeItem().PaddingLeft(10).AlignBottom().Text("হিসাবরক্ষণ ও এইচআর অনুমোদিত\nVerified Payslip QR");
                    });
                });
            });
        });

        return document.GeneratePdf();
    }

    public static byte[] GenerateExecutiveReportPdf(ExecutiveDashboardDto dashboard, ConsolidatedLedgerReportDto ledger)
    {
        EnsureFontRegistered();

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontFamily(BengaliFontFamily).FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text("নির্বাহী ও আর্থিক সমন্বয় প্রতিবেদন / Executive & Reconciliation Report")
                        .Bold().FontSize(14);
                    col.Item().Text($"Generated (UTC): {dashboard.GeneratedAtUtc:yyyy-MM-dd HH:mm:ss} | Branch Scope: {(dashboard.BranchId?.ToString() ?? "All Branches (Consolidated)")}")
                        .FontSize(9);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(8);

                    col.Item().Text("১. অপারেশন ও অর্থনৈতিক সারসংক্ষেপ / KPI Summary").Bold().FontSize(11);
                    col.Item().Text($"• Seat Occupancy (আসন ব্যবহার): {dashboard.Occupancy.ActiveEnrolled}/{dashboard.Occupancy.TotalCapacity} ({dashboard.Occupancy.OccupancyPercent:F2}%)");
                    col.Item().Text($"• Attendance Rate (উপস্থিতি হার): {dashboard.Attendance.AttendanceRatePercent:F2}% (Present {dashboard.Attendance.PresentCount}, Late {dashboard.Attendance.LateCount}, Absent {dashboard.Attendance.AbsentCount})");
                    col.Item().Text($"• Fee Collection vs Dues (আদায় বনাম বকেয়া): Collected {dashboard.Collection.TotalCollected:N2} BDT / Billed {dashboard.Collection.TotalBilled:N2} BDT (Due {dashboard.Collection.TotalDue:N2} BDT, {dashboard.Collection.CollectionRatePercent:F2}%)");
                    col.Item().Text($"• Income vs Expense (আয় বনাম ব্যয়): Income {dashboard.IncomeExpense.TotalIncome:N2} BDT | Expense {dashboard.IncomeExpense.TotalExpense:N2} BDT | Net Surplus {dashboard.IncomeExpense.NetSurplus:N2} BDT");

                    col.Item().PaddingTop(6).Text("২. সমন্বিত খতিয়ান / Consolidated Ledger").Bold().FontSize(11);
                    col.Item().Text($"Total Debit: {ledger.TotalDebit:N2} BDT | Total Credit: {ledger.TotalCredit:N2} BDT | Balanced: {(ledger.IsBalanced ? "YES (সুষম)" : "NO (অসঙ্গতি)")}");

                    col.Item().PaddingTop(4).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(2.2f);
                            columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(1.2f);
                        });

                        table.Header(header =>
                        {
                            header.Cell().BorderBottom(1).PaddingVertical(3).Text("Branch").Bold();
                            header.Cell().BorderBottom(1).PaddingVertical(3).Text("Code").Bold();
                            header.Cell().BorderBottom(1).PaddingVertical(3).Text("Account").Bold();
                            header.Cell().BorderBottom(1).PaddingVertical(3).AlignRight().Text("Debit").Bold();
                            header.Cell().BorderBottom(1).PaddingVertical(3).AlignRight().Text("Credit").Bold();
                        });

                        foreach (var line in ledger.Lines.Take(40))
                        {
                            table.Cell().PaddingVertical(2).Text(line.BranchCode);
                            table.Cell().PaddingVertical(2).Text(line.AccountCode);
                            table.Cell().PaddingVertical(2).Text($"{line.AccountNameEn} ({line.AccountNameBn})");
                            table.Cell().PaddingVertical(2).AlignRight().Text($"{line.TotalDebit:N2}");
                            table.Cell().PaddingVertical(2).AlignRight().Text($"{line.TotalCredit:N2}");
                        }
                    });
                });
            });
        });

        return document.GeneratePdf();
    }

    public string BuildSignedQrPayload(string receiptNumber, decimal totalAmountBdt)
    {
        var canonical = $"{receiptNumber.Trim().ToUpperInvariant()}|{totalAmountBdt:F2}";
        var sig = HMACSHA256.HashData(_qrSigningKey, Encoding.UTF8.GetBytes(canonical));
        var shortSigHex = Convert.ToHexStringLower(sig)[..24];
        return $"SMSQR|v1|{canonical}|{shortSigHex}";
    }

    public bool VerifySignedQrPayload(string qrPayload)
    {
        var parts = qrPayload.Split('|');
        if (parts.Length != 5 || parts[0] != "SMSQR" || parts[1] != "v1")
            return false;

        if (!decimal.TryParse(parts[3], out var amount))
            return false;

        var expected = BuildSignedQrPayload(parts[2], amount);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(qrPayload),
            Encoding.UTF8.GetBytes(expected));
    }

    private static byte[] RenderQrPng(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        using var pngQr = new PngByteQRCode(data);
        return pngQr.GetGraphic(6);
    }

    private static void EnsureFontRegistered()
    {
        if (Interlocked.Exchange(ref _fontInitialized, 1) == 1)
            return;

        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

        var assembly = typeof(BanglaReceiptPdfGenerator).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("NotoSansBengali.ttf", StringComparison.OrdinalIgnoreCase));

        if (resourceName is not null)
        {
            using var stream = assembly.GetManifestResourceStream(resourceName)!;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            ms.Position = 0;
            FontManager.RegisterFontFromStream(ms);
        }
    }
}
