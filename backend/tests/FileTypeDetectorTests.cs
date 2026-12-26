using Emprendemos.Services;

namespace Emprendemos.Tests;

public sealed class FileTypeDetectorTests
{
    [Fact]
    public async Task RejectsBinaryContentAfterFirst256Kilobytes()
    {
        using var stream=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(new string('a',300_000)+"\0"));
        Assert.False((await Emprendemos.Services.FileTypeDetector.ValidateAsync("prueba.txt",stream)).IsValid);
    }

    [Fact]
    public async Task AcceptsUtf8CharacterAcrossPreviousSampleBoundary()
    {
        using var stream=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(new string('a',262_143)+"á"));
        Assert.True((await Emprendemos.Services.FileTypeDetector.ValidateAsync("prueba.txt",stream)).IsValid);
        Assert.Equal(0,stream.Position);
    }

    [Fact]
    public async Task AcceptsBasicPdf()
    {
        await using var stream=new MemoryStream("%PDF-1.7\n1 0 obj\n<<>>\nendobj"u8.ToArray());
        var result=await FileTypeDetector.ValidateAsync("contrato.pdf",stream);
        Assert.True(result.IsValid);
        Assert.Equal("application/pdf",result.MimeType);
    }

    [Fact]
    public async Task RejectsPdfWithJavaScript()
    {
        await using var stream=new MemoryStream("%PDF-1.7\n/JavaScript"u8.ToArray());
        var result=await FileTypeDetector.ValidateAsync("contrato.pdf",stream);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task RejectsExecutableExtension()
    {
        await using var stream=new MemoryStream(new byte[]{0x4D,0x5A});
        var result=await FileTypeDetector.ValidateAsync("malware.exe",stream);
        Assert.False(result.IsValid);
    }
}
