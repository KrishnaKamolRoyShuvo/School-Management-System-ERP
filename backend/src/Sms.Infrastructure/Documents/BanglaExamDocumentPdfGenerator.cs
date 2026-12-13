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

public sealed record StudentIdCardPdfModel(
    string InstitutionNameBn,
    string InstitutionNameEn,
    string BranchDisplay,
    string StudentCode,
    string StudentNameBn,
    string StudentNameEn,
    string ClassNameEn,
    string SectionName,
    int RollNumber,
    string BloodGroup);

public sealed record TabulationSheetPdfModel(
    string InstitutionNameBn,
    string InstitutionNameEn,
    string BranchDisplay,
    string ExamNameBn,
    string ExamNameEn,
    IReadOnlyList<PublishedStudentResultDto> Results);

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

    public byte[] GenerateStudentIdCardPdf(StudentIdCardPdfModel model)
    {
        var payload = BuildSignedPayload("SMSID", model.StudentCode, $"{model.ClassNameEn}-{model.SectionName}-R{model.RollNumber}");
        var qrPng = RenderQrPng(payload);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A6);
                page.Margin(18);
                page.DefaultTextStyle(x => x.FontFamily(BengaliFontFamily).FontSize(10));

                page.Content().Border(1.5f).BorderColor(Colors.Teal.Darken2).Padding(14).Column(col =>
                {
                    col.Spacing(6);
                    col.Item().Text(model.InstitutionNameBn).Bold().FontSize(13).FontColor(Colors.Teal.Darken3);
                    col.Item().Text($"{model.InstitutionNameEn} · {model.BranchDisplay}").FontSize(9).FontColor(Colors.Grey.Darken2);
                    col.Item().LineHorizontal(1).LineColor(Colors.Teal.Lighten3);
                    col.Item().Text("STUDENT IDENTITY CARD / শিক্ষার্থী পরিচয়পত্র").Bold().FontSize(10).FontColor(Colors.Teal.Darken2);
                    col.Item().Text($"{model.StudentNameEn}").Bold().FontSize(12);
                    col.Item().Text($"{model.StudentNameBn}").FontSize(11);
                    col.Item().Text($"ID: {model.StudentCode}");
                    col.Item().Text($"Class: {model.ClassNameEn} · Section {model.SectionName} · Roll {model.RollNumber}");
                    col.Item().Text($"Blood Group: {model.BloodGroup}");
                    col.Item().PaddingTop(8).Row(row =>
                    {
                        row.ConstantItem(68).Image(qrPng);
                        row.RelativeItem().PaddingLeft(10).AlignBottom().Text("Authorized School ID QR\nVerify via School ERP");
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public byte[] GenerateExamTabulationSheetPdf(TabulationSheetPdfModel model)
    {
        var payload = BuildSignedPayload("SMSTAB", model.ExamNameEn, $"{model.Results.Count}-STUDENTS");
        var qrPng = RenderQrPng(payload);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontFamily(BengaliFontFamily).FontSize(9.5f));

                page.Header().Column(col =>
                {
                    col.Item().Text(model.InstitutionNameBn).Bold().FontSize(15).FontColor(Colors.Teal.Darken3);
                    col.Item().Text($"{model.InstitutionNameEn} · {model.BranchDisplay}").FontSize(10).FontColor(Colors.Grey.Darken1);
                    col.Item().Text($"Tabulation & Merit Sheet — {model.ExamNameEn} ({model.ExamNameBn})").Bold().FontSize(11);
                    col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(8);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(45);
                            cols.RelativeColumn(2.4f);
                            cols.RelativeColumn(1.2f);
                            cols.RelativeColumn(1.0f);
                            cols.RelativeColumn(0.9f);
                            cols.RelativeColumn(1.1f);
                        });
                        table.Header(h =>
                        {
                            h.Cell().Background(Colors.Teal.Lighten5).Padding(4).Text("Merit").Bold();
                            h.Cell().Background(Colors.Teal.Lighten5).Padding(4).Text("Student Name").Bold();
                            h.Cell().Background(Colors.Teal.Lighten5).Padding(4).Text("Total Marks").Bold();
                            h.Cell().Background(Colors.Teal.Lighten5).Padding(4).Text("GPA").Bold();
                            h.Cell().Background(Colors.Teal.Lighten5).Padding(4).Text("Grade").Bold();
                            h.Cell().Background(Colors.Teal.Lighten5).Padding(4).Text("Result").Bold();
                        });

                        foreach (var r in model.Results)
                        {
                            var subjects = r.Subjects ?? [];
                            var totalObtained = subjects.Sum(s => s.Obtained);
                            var totalMax = subjects.Sum(s => s.MaxMarks);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(r.MeritPosition?.ToString() ?? "—");
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(4).Text($"{r.StudentNameEn} ({r.StudentNameBn})");
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(4).Text($"{totalObtained:F1} / {totalMax:F0}");
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(r.Gpa.ToString("F2"));
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(r.LetterGrade);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(4).Text(r.Passed ? "PASS" : "FAIL");
                        }
                    });

                    col.Item().PaddingTop(10).Row(row =>
                    {
                        row.ConstantItem(56).Image(qrPng);
                        row.RelativeItem().PaddingLeft(10).AlignBottom().Text("অধ্যক্ষ / পরীক্ষা নিয়ন্ত্রকের স্বাক্ষর\nAuthenticated Tabulation Sheet QR");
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
