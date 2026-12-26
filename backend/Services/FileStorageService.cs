using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Emprendemos.Services;

public sealed class FileStorageService(IOptions<FileOptions> options, ClamAvScanner scanner)
{
    private readonly FileOptions _options = options.Value;

    public async Task<(StoredFile? File, string? Error)> StoreAsync(IFormFile upload, CancellationToken cancellationToken = default)
    {
        if (upload.Length <= 0) return (null, "El archivo está vacío.");
        if (upload.Length > _options.MaxBytes) return (null, $"El archivo supera el límite de {_options.MaxBytes / 1024 / 1024} MB.");

        await using var input = upload.OpenReadStream();
        var validation = await FileTypeDetector.ValidateAsync(upload.FileName, input, cancellationToken);
        if (!validation.IsValid) return (null, validation.Error);

        var scan = await scanner.ScanAsync(input, cancellationToken);
        if (!scan.Clean) return (null, $"Archivo rechazado por seguridad: {scan.Message}");

        var now = DateTimeOffset.UtcNow;
        var relativeDirectory = Path.Combine(now.Year.ToString("0000"), now.Month.ToString("00"));
        var root = NormalizeRoot(_options.RootPath);
        var directory = Path.GetFullPath(Path.Combine(root, relativeDirectory));
        if (!IsInsideRoot(root, directory)) return (null, "Ruta de almacenamiento inválida.");
        Directory.CreateDirectory(directory);

        var storedName = $"{Guid.NewGuid():N}{validation.Extension}";
        var fullPath = Path.Combine(directory, storedName);
        input.Position = 0;
        await using (var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, System.IO.FileOptions.Asynchronous))
            await input.CopyToAsync(output, cancellationToken);

        await using var hashStream = File.OpenRead(fullPath);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(hashStream, cancellationToken)).ToLowerInvariant();
        var relativePath = Path.Combine(relativeDirectory, storedName).Replace('\\','/');
        return (new StoredFile(storedName, relativePath, validation.Extension, validation.MimeType, upload.Length, hash), null);
    }

    public string ResolvePath(string relativePath)
    {
        var root = NormalizeRoot(_options.RootPath);
        var full = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!IsInsideRoot(root, full)) throw new InvalidOperationException("Ruta de documento inválida.");
        return full;
    }

    private static string NormalizeRoot(string rootPath)
    {
        var root = Path.GetFullPath(rootPath);
        return Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
    }

    private static bool IsInsideRoot(string normalizedRoot, string candidate)
    {
        var normalizedCandidate = Path.GetFullPath(candidate);
        return normalizedCandidate.StartsWith(normalizedRoot, StringComparison.Ordinal);
    }
}
