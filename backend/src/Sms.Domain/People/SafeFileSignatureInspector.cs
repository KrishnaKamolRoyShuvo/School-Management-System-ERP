namespace Sms.Domain.People;

/// <summary>
/// Validates uploaded file signatures (magic bytes) rather than trusting client extensions (SEC-012).
/// </summary>
public static class SafeFileSignatureInspector
{
    public static (bool IsAllowed, string? DetectedMimeType) Inspect(ReadOnlySpan<byte> headerBytes, long totalBytes)
    {
        if (totalBytes <= 0 || totalBytes > 10 * 1024 * 1024 || headerBytes.Length < 4)
            return (false, null);

        // PDF: %PDF-
        if (headerBytes.Length >= 5 &&
            headerBytes[0] == 0x25 && headerBytes[1] == 0x50 && headerBytes[2] == 0x44 &&
            headerBytes[3] == 0x46 && headerBytes[4] == 0x2D)
        {
            return (true, "application/pdf");
        }

        // JPEG: FF D8 FF
        if (headerBytes[0] == 0xFF && headerBytes[1] == 0xD8 && headerBytes[2] == 0xFF)
        {
            return (true, "image/jpeg");
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (headerBytes.Length >= 8 &&
            headerBytes[0] == 0x89 && headerBytes[1] == 0x50 && headerBytes[2] == 0x4E &&
            headerBytes[3] == 0x47 && headerBytes[4] == 0x0D && headerBytes[5] == 0x0A &&
            headerBytes[6] == 0x1A && headerBytes[7] == 0x0A)
        {
            return (true, "image/png");
        }

        return (false, null);
    }
}
