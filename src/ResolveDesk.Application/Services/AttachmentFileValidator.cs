using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.Services;

public sealed record ValidatedAttachmentFile(
    byte[] Content,
    long SizeBytes,
    string SanitizedFileName,
    string SafeExtension,
    string NormalizedContentType);

public static class AttachmentFileValidator
{
    public const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5,242,880 bytes
    public const int MaxFileNameLength = 255;

    private const int ReadBufferSize = 81920;

    private static readonly Dictionary<string, (string CanonicalContentType, string[] AllowedContentTypes)> AllowedFormats =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = ("application/pdf", ["application/pdf"]),
            [".png"] = ("image/png", ["image/png"]),
            [".jpg"] = ("image/jpeg", ["image/jpeg", "image/jpg"]),
            [".jpeg"] = ("image/jpeg", ["image/jpeg", "image/jpg"]),
            [".webp"] = ("image/webp", ["image/webp"]),
            [".txt"] = ("text/plain", ["text/plain"]),
            [".csv"] = ("text/csv", ["text/csv", "application/vnd.ms-excel"]),
            [".docx"] = (
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"]),
            [".xlsx"] = (
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"])
        };

    private static readonly byte[] PdfMagic = [0x25, 0x50, 0x44, 0x46, 0x2D]; // %PDF-
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47];       // .PNG
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];            // JPEG SOI + marker
    private static readonly byte[] RiffMagic = [0x52, 0x49, 0x46, 0x46];      // RIFF
    private static readonly byte[] WebpMagic = [0x57, 0x45, 0x42, 0x50];      // WEBP
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];       // PK..

    public static async Task<ValidatedAttachmentFile> ValidateAsync(
        AttachmentUploadInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.Content is null)
        {
            throw new BusinessRuleException("El archivo adjunto es obligatorio.");
        }

        if (input.DeclaredLength.HasValue && input.DeclaredLength.Value > MaxFileSizeBytes)
        {
            throw new PayloadTooLargeException(
                $"El archivo adjunto excede el tamaño máximo permitido de {MaxFileSizeBytes} bytes (5 MB).");
        }

        var (sanitizedFileName, safeExtension) = SanitizeAndValidateFileName(input.FileName);

        if (!AllowedFormats.TryGetValue(safeExtension, out var formatRule))
        {
            throw new BusinessRuleException(
                $"La extensión '{safeExtension}' no está permitida para archivos adjuntos.");
        }

        var declaredMime = NormalizeMimeType(input.ContentType);
        if (string.IsNullOrEmpty(declaredMime)
            || !formatRule.AllowedContentTypes.Contains(declaredMime, StringComparer.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(
                $"El tipo MIME '{input.ContentType}' no es válido o no corresponde a la extensión '{safeExtension}'.");
        }

        var bytes = await ReadBoundedBytesAsync(input.Content, cancellationToken);
        if (bytes.Length == 0)
        {
            throw new BusinessRuleException("El archivo adjunto no puede estar vacío.");
        }

        ValidateContentSignature(safeExtension, bytes);

        return new ValidatedAttachmentFile(
            bytes,
            bytes.LongLength,
            sanitizedFileName,
            safeExtension,
            formatRule.CanonicalContentType);
    }

    public static (string SanitizedFileName, string SafeExtension) SanitizeAndValidateFileName(string? rawFileName)
    {
        if (string.IsNullOrWhiteSpace(rawFileName))
        {
            throw new BusinessRuleException("El nombre del archivo adjunto es obligatorio.");
        }

        var normalizedSlashes = rawFileName.Replace('\\', '/');
        var fileNameOnly = Path.GetFileName(normalizedSlashes);

        var cleanedChars = new char[fileNameOnly.Length];
        var cleanedLength = 0;
        foreach (var ch in fileNameOnly)
        {
            if (!char.IsControl(ch) && ch != '/' && ch != '\\')
            {
                cleanedChars[cleanedLength++] = ch;
            }
        }

        var sanitized = new string(cleanedChars, 0, cleanedLength).Trim();
        if (string.IsNullOrWhiteSpace(sanitized) || sanitized is "." or "..")
        {
            throw new BusinessRuleException("El nombre del archivo adjunto no es válido.");
        }

        var extension = Path.GetExtension(sanitized).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension))
        {
            throw new BusinessRuleException("El archivo adjunto debe incluir una extensión válida.");
        }

        var baseName = Path.GetFileNameWithoutExtension(sanitized).Trim();
        if (string.IsNullOrWhiteSpace(baseName))
        {
            throw new BusinessRuleException("El nombre del archivo adjunto no es válido.");
        }

        if (sanitized.Length > MaxFileNameLength)
        {
            var maxBaseLength = MaxFileNameLength - extension.Length;
            if (maxBaseLength <= 0)
            {
                throw new BusinessRuleException("La extensión del archivo adjunto excede la longitud máxima permitida.");
            }

            baseName = baseName[..Math.Min(baseName.Length, maxBaseLength)].TrimEnd();
            if (string.IsNullOrWhiteSpace(baseName))
            {
                throw new BusinessRuleException("El nombre del archivo adjunto no es válido.");
            }

            sanitized = $"{baseName}{extension}";
        }
        else
        {
            sanitized = $"{baseName}{extension}";
        }

        return (sanitized, extension);
    }

    private static string NormalizeMimeType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return string.Empty;
        }

        var semicolonIndex = contentType.IndexOf(';');
        var mediaType = semicolonIndex >= 0
            ? contentType[..semicolonIndex]
            : contentType;

        return mediaType.Trim().ToLowerInvariant();
    }

    private static async Task<byte[]> ReadBoundedBytesAsync(
        Stream content,
        CancellationToken cancellationToken)
    {
        using var memoryStream = new MemoryStream();
        var buffer = new byte[ReadBufferSize];
        long totalRead = 0;

        while (true)
        {
            var remainingAllowed = (MaxFileSizeBytes + 1) - totalRead;
            var toRead = (int)Math.Min(buffer.Length, remainingAllowed);

            var bytesRead = await content.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken);
            if (bytesRead == 0)
            {
                break;
            }

            totalRead += bytesRead;
            if (totalRead > MaxFileSizeBytes)
            {
                throw new PayloadTooLargeException(
                    $"El archivo adjunto excede el tamaño máximo permitido de {MaxFileSizeBytes} bytes (5 MB).");
            }

            memoryStream.Write(buffer, 0, bytesRead);
        }

        return memoryStream.ToArray();
    }

    private static void ValidateContentSignature(string safeExtension, byte[] bytes)
    {
        var isValid = safeExtension switch
        {
            ".pdf" => StartsWith(bytes, PdfMagic),
            ".png" => StartsWith(bytes, PngMagic),
            ".jpg" or ".jpeg" => StartsWith(bytes, JpegMagic),
            ".webp" => bytes.Length >= 12
                && StartsWith(bytes, RiffMagic)
                && bytes.AsSpan(8, 4).SequenceEqual(WebpMagic),
            ".docx" or ".xlsx" => StartsWith(bytes, ZipMagic),
            ".txt" or ".csv" => Array.IndexOf(bytes, (byte)0) < 0,
            _ => false
        };

        if (!isValid)
        {
            throw new BusinessRuleException(
                $"El contenido binario del archivo no coincide con el formato declarado '{safeExtension}'.");
        }
    }

    private static bool StartsWith(byte[] source, byte[] prefix) =>
        source.Length >= prefix.Length && source.AsSpan(0, prefix.Length).SequenceEqual(prefix);
}
