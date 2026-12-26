namespace Emprendemos.Services;

public sealed class FileOptions
{
    public string RootPath { get; set; } = "data/files";
    public long MaxBytes { get; set; } = 52_428_800;
}

public sealed class ClamAvOptions
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 3310;
}

public sealed record FileValidationResult(bool IsValid, string? Error, string Extension, string MimeType);
public sealed record StoredFile(string StoredFileName, string StoragePath, string Extension, string MimeType, long SizeBytes, string Sha256Hash);
