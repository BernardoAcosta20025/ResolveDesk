using System.Text;
using ResolveDesk.Application.DTOs.Tickets;
using ResolveDesk.Application.Services;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.Application.UnitTests;

public sealed class AttachmentFileValidatorTests
{
    public static IEnumerable<object[]> ValidBinaryFormats()
    {
        yield return ["manual.pdf", "application/pdf", "%PDF-1.7\ncontent"u8.ToArray(), ".pdf", "application/pdf"];
        yield return ["captura.png", "image/png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, ".png", "image/png"];
        yield return ["foto.jpg", "image/jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 }, ".jpg", "image/jpeg"];
        yield return ["foto.jpeg", "image/jpg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE1, 0x01, 0x02 }, ".jpeg", "image/jpeg"];
        yield return ["banner.webp", "image/webp", new byte[] { 0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50, 0x56 }, ".webp", "image/webp"];
        yield return [
            "reporte.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x14, 0x00 },
            ".docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
        ];
        yield return [
            "datos.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x14, 0x00 },
            ".xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        ];
        yield return ["log.txt", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Linea 1\nLinea 2"), ".txt", "text/plain"];
        yield return ["export.csv", "text/csv", Encoding.UTF8.GetBytes("id,nombre\n1,prueba"), ".csv", "text/csv"];
        yield return ["excel.csv", "application/vnd.ms-excel", Encoding.UTF8.GetBytes("a,b\n1,2"), ".csv", "text/csv"];
    }

    [Theory]
    [MemberData(nameof(ValidBinaryFormats))]
    public async Task ValidateAsync_ValidSupportedFormats_ReturnsValidatedMetadataAndContent(
        string fileName,
        string contentType,
        byte[] contentBytes,
        string expectedExtension,
        string expectedNormalizedMime)
    {
        using var stream = new MemoryStream(contentBytes);
        var input = new AttachmentUploadInput(stream, fileName, contentType, contentBytes.LongLength);

        var result = await AttachmentFileValidator.ValidateAsync(input);

        Assert.Equal(contentBytes, result.Content);
        Assert.Equal(contentBytes.LongLength, result.SizeBytes);
        Assert.Equal(fileName, result.SanitizedFileName);
        Assert.Equal(expectedExtension, result.SafeExtension);
        Assert.Equal(expectedNormalizedMime, result.NormalizedContentType);
    }

    [Fact]
    public async Task ValidateAsync_EmptyFile_ThrowsBusinessRuleException()
    {
        using var stream = new MemoryStream([]);
        var input = new AttachmentUploadInput(stream, "vacio.txt", "text/plain", 0);

        await Assert.ThrowsAsync<BusinessRuleException>(() => AttachmentFileValidator.ValidateAsync(input));
    }

    [Fact]
    public async Task ValidateAsync_ExactMaxSize5242880Bytes_Succeeds()
    {
        var bytes = new byte[AttachmentFileValidator.MaxFileSizeBytes];
        bytes[0] = (byte)'%';
        bytes[1] = (byte)'P';
        bytes[2] = (byte)'D';
        bytes[3] = (byte)'F';
        bytes[4] = (byte)'-';

        using var stream = new MemoryStream(bytes);
        var input = new AttachmentUploadInput(stream, "limite.pdf", "application/pdf", bytes.LongLength);

        var result = await AttachmentFileValidator.ValidateAsync(input);

        Assert.Equal(5_242_880L, result.SizeBytes);
        Assert.Equal(5_242_880, result.Content.Length);
        Assert.Equal(".pdf", result.SafeExtension);
    }

    [Fact]
    public async Task ValidateAsync_OneByteOverMaxSize_WithNullDeclaredLength_ThrowsPayloadTooLargeException()
    {
        var bytes = new byte[AttachmentFileValidator.MaxFileSizeBytes + 1];
        bytes[0] = (byte)'%';
        bytes[1] = (byte)'P';
        bytes[2] = (byte)'D';
        bytes[3] = (byte)'F';
        bytes[4] = (byte)'-';

        using var stream = new MemoryStream(bytes);
        var input = new AttachmentUploadInput(stream, "excedido.pdf", "application/pdf", DeclaredLength: null);

        await Assert.ThrowsAsync<PayloadTooLargeException>(() => AttachmentFileValidator.ValidateAsync(input));
    }

    [Fact]
    public async Task ValidateAsync_DeclaredLengthExceedsMaxSize_ThrowsPayloadTooLargeException()
    {
        using var stream = new MemoryStream("%PDF-1.7"u8.ToArray());
        var input = new AttachmentUploadInput(
            stream,
            "declarado-grande.pdf",
            "application/pdf",
            DeclaredLength: AttachmentFileValidator.MaxFileSizeBytes + 1);

        await Assert.ThrowsAsync<PayloadTooLargeException>(() => AttachmentFileValidator.ValidateAsync(input));
    }

    [Theory]
    [InlineData("malware.exe", "application/octet-stream")]
    [InlineData("vector.svg", "image/svg+xml")]
    [InlineData("pagina.html", "text/html")]
    [InlineData("script.js", "application/javascript")]
    [InlineData("sin_extension", "text/plain")]
    public async Task ValidateAsync_ProhibitedExtensions_ThrowsBusinessRuleException(
        string fileName,
        string contentType)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("contenido cualquiera"));
        var input = new AttachmentUploadInput(stream, fileName, contentType, 20);

        await Assert.ThrowsAsync<BusinessRuleException>(() => AttachmentFileValidator.ValidateAsync(input));
    }

    [Theory]
    [InlineData("documento.pdf", "text/html")]
    [InlineData("documento.pdf", "image/png")]
    [InlineData("imagen.png", "image/svg+xml")]
    [InlineData("imagen.jpg", "application/octet-stream")]
    [InlineData("notas.txt", "text/html")]
    [InlineData("notas.txt", "")]
    public async Task ValidateAsync_MimeSpoofingOrMismatch_ThrowsBusinessRuleException(
        string fileName,
        string spoofedContentType)
    {
        using var stream = new MemoryStream("%PDF-1.7 contenido"u8.ToArray());
        var input = new AttachmentUploadInput(stream, fileName, spoofedContentType, 18);

        await Assert.ThrowsAsync<BusinessRuleException>(() => AttachmentFileValidator.ValidateAsync(input));
    }

    [Theory]
    [InlineData("falso.pdf", "application/pdf", new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03 })]
    [InlineData("falso.png", "image/png", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D })]
    [InlineData("falso.jpg", "image/jpeg", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D })]
    [InlineData("falso.webp", "image/webp", new byte[] { 0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00, 0x41, 0x56, 0x49, 0x20 })]
    [InlineData("falso.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", new byte[] { 0x01, 0x02, 0x03, 0x04 })]
    [InlineData("falso.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", new byte[] { 0x50, 0x4B, 0x05, 0x06 })]
    public async Task ValidateAsync_InvalidMagicBytes_ThrowsBusinessRuleException(
        string fileName,
        string contentType,
        byte[] invalidBytes)
    {
        using var stream = new MemoryStream(invalidBytes);
        var input = new AttachmentUploadInput(stream, fileName, contentType, invalidBytes.LongLength);

        await Assert.ThrowsAsync<BusinessRuleException>(() => AttachmentFileValidator.ValidateAsync(input));
    }

    [Theory]
    [InlineData("binario.txt", "text/plain")]
    [InlineData("binario.csv", "text/csv")]
    public async Task ValidateAsync_TextOrCsvContainingNullByte_ThrowsBusinessRuleException(
        string fileName,
        string contentType)
    {
        var bytes = new byte[] { (byte)'a', (byte)',', 0x00, (byte)'b' };
        using var stream = new MemoryStream(bytes);
        var input = new AttachmentUploadInput(stream, fileName, contentType, bytes.LongLength);

        await Assert.ThrowsAsync<BusinessRuleException>(() => AttachmentFileValidator.ValidateAsync(input));
    }

    [Theory]
    [InlineData("../../etc/passwd/evidencia.pdf", "evidencia.pdf")]
    [InlineData(@"C:\Users\Admin\Desktop\captura.png", "captura.png")]
    [InlineData("reporte\r\nmalicioso\t.txt", "reportemalicioso.txt")]
    public void SanitizeAndValidateFileName_PathTraversalAndControlChars_ReturnsSafeFileName(
        string rawFileName,
        string expectedSanitized)
    {
        var (sanitized, _) = AttachmentFileValidator.SanitizeAndValidateFileName(rawFileName);

        Assert.Equal(expectedSanitized, sanitized);
    }

    [Fact]
    public void SanitizeAndValidateFileName_LongNameOver255Chars_TruncatesPreservingExtension()
    {
        var longBaseName = new string('a', 300);
        var rawFileName = $"{longBaseName}.PDF";

        var (sanitized, safeExtension) = AttachmentFileValidator.SanitizeAndValidateFileName(rawFileName);

        Assert.Equal(255, sanitized.Length);
        Assert.Equal(".pdf", safeExtension);
        Assert.EndsWith(".pdf", sanitized, StringComparison.Ordinal);
        Assert.Equal(new string('a', 251) + ".pdf", sanitized);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../../")]
    [InlineData("\r\n\t")]
    [InlineData(".pdf")]
    public void SanitizeAndValidateFileName_EmptyOrInvalidResult_ThrowsBusinessRuleException(string rawFileName)
    {
        Assert.Throws<BusinessRuleException>(() => AttachmentFileValidator.SanitizeAndValidateFileName(rawFileName));
    }
}
