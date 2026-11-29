using System.Security.Cryptography;
using System.Text;
using QRCoder;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Sms.Contracts.Exams;

namespace Sms.Infrastructure.Documents;

public sealed record ExamReportCardPdfModel(
    string InstitutionNameBn,
    string InstitutionNameEn,
    string BranchDisplay,
    string ExamNameBn,
    string ExamNameEn,
    string StudentCode,
    PublishedStudentResultDto Result);

public sealed record ExamAdmitCardPdfModel(
    string InstitutionNameBn,
    string InstitutionNameEn,
    string BranchDisplay,
    string ExamNameBn,
    string ExamNameEn,
    string StudentCode,
    string StudentNameBn,
    string StudentNameEn,
    IReadOnlyList<ExamRoutineEntryDto> Routine);

public sealed class BanglaExamDocumentPdfGenerator
{
    private const string BengaliFontFamily = "Noto Sans Bengali";
    private static int _fontInitialized;
    private readonly byte[] _qrSigningKey;

    public BanglaExamDocumentPdfGenerator(byte[] qrSigningKey)
    {
        _qrSigningKey = qrSigningKey;
        EnsureFontRegistered();
    }

    public byte[] GenerateReportCardPdf(ExamReportCardPdfModel model)
    {
        var payload = BuildSignedPayload("SMSRPT", model.StudentCode, model.Result.Gpa.ToString("F2"));
        var qrPng = RenderQrPng(payload);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontFamily(BengaliFontFamily).FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text(model.InstitutionNameBn).Bold().FontSize(15);
                    col.Item().Text($"{model.InstitutionNameEn} · {model.BranchDisplay}").FontSize(9);
                    col.Item().PaddingTop(4).Text($"{model.ExamNameBn} ({model.ExamNameEn}) — একাডেমিক ট্রান্সক্রিপ্ট / Report Card").Bold().FontSize(11);
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Item().Text($"শিক্ষার্থী: {model.Result.StudentNameBn} ({model.Result.StudentNameEn}) · ID: {model.StudentCode}");
                    col.Item().Text($"GPA: {model.Result.Gpa:F2} · Grade: {model.Result.LetterGrade} · Status: {(model.Result.Passed ? "Passed / উত্তীর্ণ" : "Failed / অকৃতকার্য")} · Merit: {model.Result.MeritPosition?.ToString() ?? "-"}");

                    col.Item().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3);
                            c.RelativeColumn(1);
                            c.RelativeColumn(1);
                            c.RelativeColumn(1);
                        });

                        table.Header(h =>
                        {
                            h.Cell().BorderBottom(1).PaddingVertical(3).Text("Subject / বিষয়").Bold();
                            h.Cell().BorderBottom(1).PaddingVertical(3).AlignRight().Text("Marks").Bold();
                            h.Cell().BorderBottom(1).PaddingVertical(3).AlignRight().Text("GP").Bold();
                            h.Cell().BorderBottom(1).PaddingVertical(3).AlignRight().Text("Grade").Bold();
                        });

                        foreach (var sub in model.Result.Subjects)
                        {
                            var label = sub.IsFourthOptional ? $"{sub.Label} (4th)" : sub.Label;
                            table.Cell().PaddingVertical(3).Text(label);
                            table.Cell().PaddingVertical(3).AlignRight().Text($"{sub.Obtained:F1} / {sub.MaxMarks:F0}");
                            table.Cell().PaddingVertical(3).AlignRight().Text($"{sub.GradePoint:F2}");
                            table.Cell().PaddingVertical(3).AlignRight().Text(sub.LetterGrade);
                        }
                    });

                    col.Item().PaddingTop(14).Row(row =>
                    {
                        row.ConstantItem(72).Image(qrPng);
                        row.RelativeItem().PaddingLeft(10).AlignBottom().Text("অধ্যক্ষের স্বাক্ষর ও যাচাইকৃত QR\nVerified Academic Transcript");
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public byte[] GenerateAdmitCardPdf(ExamAdmitCardPdfModel model)
    {
        var payload = BuildSignedPayload("SMSADM", model.StudentCode, model.ExamNameEn);
        var qrPng = RenderQrPng(payload);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A5);
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontFamily(BengaliFontFamily).FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text(model.InstitutionNameBn).Bold().FontSize(13);
                    col.Item().Text($"{model.InstitutionNameEn} · {model.BranchDisplay}").FontSize(8);
                    col.Item().PaddingTop(4).Text($"প্রবেশপত্র / ADMIT CARD — {model.ExamNameBn}").Bold().FontSize(11);
                });

                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Item().Text($"শিক্ষার্থী: {model.StudentNameBn} ({model.StudentNameEn})");
                    col.Item().Text($"Student ID: {model.StudentCode}");

                    col.Item().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2);
                            c.RelativeColumn(2);
                            c.RelativeColumn(2);
                        });

                        table.Header(h =>
                        {
                            h.Cell().BorderBottom(1).PaddingVertical(2).Text("Subject").Bold();
                            h.Cell().BorderBottom(1).PaddingVertical(2).Text("Date").Bold();
                            h.Cell().BorderBottom(1).PaddingVertical(2).Text("Time").Bold();
                        });

                        foreach (var entry in model.Routine)
                        {
                            table.Cell().PaddingVertical(2).Text(entry.SubjectCode);
                            table.Cell().PaddingVertical(2).Text(entry.ExamDate.ToString("yyyy-MM-dd"));
                            table.Cell().PaddingVertical(2).Text($"{entry.StartTime:HH:mm}-{entry.EndTime:HH:mm}");
                        }
                    });

                    col.Item().PaddingTop(10).Row(row =>
                    {
                        row.ConstantItem(64).Image(qrPng);
                        row.RelativeItem().PaddingLeft(10).AlignBottom().Text("পরীক্ষা নিয়ন্ত্রকের স্বাক্ষর\nAuthorized Admit Card QR");
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    private string BuildSignedPayload(string prefix, string studentCode, string detail)
    {
        var canonical = $"{studentCode.Trim().ToUpperInvariant()}|{detail}";
        var sig = HMACSHA256.HashData(_qrSigningKey, Encoding.UTF8.GetBytes(canonical));
        return $"{prefix}|v1|{canonical}|{Convert.ToHexStringLower(sig)[..20]}";
    }

    private static byte[] RenderQrPng(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        using var png = new PngByteQRCode(data);
        return png.GetGraphic(5);
    }

    private static void EnsureFontRegistered()
    {
        if (Interlocked.Exchange(ref _fontInitialized, 1) == 1)
            return;

        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

        var assembly = typeof(BanglaExamDocumentPdfGenerator).Assembly;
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
