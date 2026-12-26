using System.IO.Compression;
using System.Text;

namespace Emprendemos.Services;

public static class FileTypeDetector
{
    private const int MaxArchiveEntries = 5_000;
    private const long MaxArchiveUncompressedBytes = 209_715_200; // 200 MB de contenido expandido.
    private const int SuspiciousCompressionRatio = 250;

    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".docx", ".xlsx", ".txt", ".csv", ".png", ".jpg", ".jpeg", ".webp", ".tif", ".tiff" };

    public static async Task<FileValidationResult> ValidateAsync(string fileName, Stream stream, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!Allowed.Contains(extension))
            return new(false, $"Formato {extension} no permitido.", extension, "application/octet-stream");

        if (!stream.CanSeek)
            return new(false, "No se pudo inspeccionar el archivo.", extension, "application/octet-stream");
        if (stream.Length == 0)
            return new(false, "El archivo está vacío.", extension, "application/octet-stream");

        stream.Position = 0;
        var header = new byte[Math.Min(16, checked((int)Math.Min(stream.Length, 16)))];
        _ = await stream.ReadAsync(header.AsMemory(), cancellationToken);
        stream.Position = 0;

        return extension switch
        {
            ".pdf" => Starts(header, "%PDF-") ? await ValidatePdfAsync(stream, extension, cancellationToken) : Invalid(extension),
            ".png" => header.Length >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ? Valid(extension, "image/png") : Invalid(extension),
            ".jpg" or ".jpeg" => header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF ? Valid(extension, "image/jpeg") : Invalid(extension),
            ".webp" => header.Length >= 12 && Encoding.ASCII.GetString(header, 0, 4) == "RIFF" && Encoding.ASCII.GetString(header, 8, 4) == "WEBP" ? Valid(extension, "image/webp") : Invalid(extension),
            ".tif" or ".tiff" => IsTiff(header) ? Valid(extension, "image/tiff") : Invalid(extension),
            ".docx" => ValidateOffice(stream, extension, "word/", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
            ".xlsx" => ValidateOffice(stream, extension, "xl/", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            ".txt" => await ValidateTextAsync(stream, extension, "text/plain", cancellationToken),
            ".csv" => await ValidateTextAsync(stream, extension, "text/csv", cancellationToken),
            _ => Invalid(extension)
        };
    }

    private static async Task<FileValidationResult> ValidatePdfAsync(Stream stream, string extension, CancellationToken cancellationToken)
    {
        // Esta inspección reduce el riesgo de acciones activas evidentes. No sustituye el análisis antimalware.
        var forbiddenTokens = new[] { "/JavaScript", "/JS", "/Launch", "/OpenAction", "/EmbeddedFile", "/RichMedia" };
        var decoder = Encoding.Latin1;
        var buffer = new byte[64 * 1024];
        var carry = string.Empty;
        try
        {
            stream.Position = 0;
            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken);
                if (read == 0) break;
                var text = carry + decoder.GetString(buffer, 0, read);
                if (forbiddenTokens.Any(token => text.Contains(token, StringComparison.OrdinalIgnoreCase)))
                    return new(false, "El PDF contiene acciones activas u objetos embebidos no admitidos.", extension, "application/pdf");
                carry = text.Length > 64 ? text[^64..] : text;
            }
            return Valid(extension, "application/pdf");
        }
        finally
        {
            stream.Position = 0;
        }
    }

    private static FileValidationResult ValidateOffice(Stream stream, string extension, string requiredPrefix, string mime)
    {
        try
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count == 0 || archive.Entries.Count > MaxArchiveEntries)
                return new(false, "El documento contiene una cantidad de archivos internos no permitida.", extension, mime);

            long totalUncompressed = 0;
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                if (name.StartsWith("/", StringComparison.Ordinal) || name.Contains("../", StringComparison.Ordinal))
                    return new(false, "El documento comprimido contiene rutas inseguras.", extension, mime);

                totalUncompressed = checked(totalUncompressed + entry.Length);
                if (totalUncompressed > MaxArchiveUncompressedBytes)
                    return new(false, "El contenido expandido del documento supera el límite de seguridad.", extension, mime);

                if (entry.CompressedLength > 0 && entry.Length / Math.Max(entry.CompressedLength, 1) > SuspiciousCompressionRatio)
                    return new(false, "El documento presenta una relación de compresión sospechosa.", extension, mime);

                if (name.Contains("vbaProject.bin", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("/embeddings/", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("embeddings/", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".js", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".vbs", StringComparison.OrdinalIgnoreCase))
                    return new(false, "El documento contiene macros, scripts u objetos embebidos no permitidos.", extension, mime);
            }

            var names = archive.Entries.Select(e => e.FullName.Replace('\\', '/')).ToArray();
            if (!names.Any(n => n.StartsWith(requiredPrefix, StringComparison.OrdinalIgnoreCase)))
                return Invalid(extension);
            if (!names.Contains("[Content_Types].xml", StringComparer.OrdinalIgnoreCase))
                return Invalid(extension);

            return Valid(extension, mime);
        }
        catch (InvalidDataException)
        {
            return Invalid(extension);
        }
        catch (OverflowException)
        {
            return new(false, "El documento declara tamaños internos inválidos.", extension, mime);
        }
        finally
        {
            stream.Position = 0;
        }
    }

    private static async Task<FileValidationResult> ValidateTextAsync(Stream stream, string extension, string mime, CancellationToken cancellationToken)
    {
        try
        {
            stream.Position = 0;
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true),
                detectEncodingFromByteOrderMarks: false, bufferSize: 8192, leaveOpen: true);
            var chars = new char[8192];
            int count;
            while ((count = await reader.ReadAsync(chars.AsMemory(), cancellationToken)) > 0)
                if (chars.AsSpan(0, count).Contains('\0'))
                    return new(false, "El archivo de texto contiene datos binarios.", extension, mime);
        }
        catch (DecoderFallbackException)
        {
            return new(false, "El archivo debe estar codificado en UTF-8.", extension, mime);
        }
        finally { stream.Position = 0; }
        return Valid(extension, mime);
    }

    private static bool Starts(byte[] bytes, string value) =>
        bytes.Length >= value.Length && Encoding.ASCII.GetString(bytes, 0, value.Length) == value;

    private static bool IsTiff(byte[] h) =>
        h.Length >= 4 && ((h[0] == 0x49 && h[1] == 0x49 && h[2] == 0x2A && h[3] == 0x00) ||
                          (h[0] == 0x4D && h[1] == 0x4D && h[2] == 0x00 && h[3] == 0x2A));

    private static FileValidationResult Valid(string ext, string mime) => new(true, null, ext, mime);
    private static FileValidationResult Invalid(string ext) =>
        new(false, "La extensión no coincide con el contenido real del archivo.", ext, "application/octet-stream");
}
