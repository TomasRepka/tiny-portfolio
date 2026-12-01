using Microsoft.Extensions.Options;
using PdfMerger.Web;
using PdfMerger.Web.Services;
using PdfSharp;
using PdfSharp.Pdf;

namespace PdfMerger.Tests;

public class PdfValidationServiceTests
{
    private static PdfValidationService CreateService(long limit = 1024 * 1024)
    {
        PdfSharpLicense.SetAgplLicense();
        return new(Options.Create(new PdfMergerOptions { MaximumFileSizeBytes = limit }));
    }

    private static MemoryStream CreatePdf(bool passwordProtected = false)
    {
        using var doc = new PdfDocument();
        doc.AddPage();
        doc.AddPage();
        if (passwordProtected) doc.SecuritySettings.UserPassword = "secret";
        var stream = new MemoryStream();
        doc.Save(stream, false);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public async Task ValidPdfReturnsPageCountAndSize()
    {
        var service = CreateService();
        using var stream = CreatePdf();
        var size = stream.Length;
        var result = await service.ValidateAsync(stream, "test.PDF");
        Assert.True(result.IsValid, result.Error);
        Assert.Equal(2, result.PageCount);
        Assert.Equal(size, result.FileSizeBytes);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task RejectsEmptyWrongExtensionInvalidContentAndOversize()
    {
        var service = CreateService(3);
        Assert.Contains("empty", (await service.ValidateAsync(new MemoryStream(), "a.pdf")).Error!);
        Assert.Contains("extension", (await service.ValidateAsync(new MemoryStream([1]), "a.txt")).Error!);
        Assert.Contains("valid PDF", (await service.ValidateAsync(new MemoryStream([1, 2]), "a.pdf")).Error!);
        Assert.Contains("size", (await service.ValidateAsync(new MemoryStream([1, 2, 3, 4]), "a.pdf")).Error!);
    }

    [Fact]
    public async Task RejectsPasswordProtectedPdf()
    {
        var service = CreateService();
        using var stream = CreatePdf(true);
        var result = await service.ValidateAsync(stream, "a.pdf");
        Assert.False(result.IsValid);
        Assert.Contains("Password", result.Error!);
    }

    [Fact]
    public async Task HonorsCancellation()
    {
        var service = CreateService();
        using var source = new CancellationTokenSource();
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ValidateAsync(new MemoryStream(), "a.pdf", source.Token));
    }

    [Fact]
    public async Task ValidatesNonSeekableStreamWithoutClosingCallerStream()
    {
        var service = CreateService();
        using var pdf = CreatePdf();
        using var stream = new NonSeekableStream(pdf.ToArray());
        var result = await service.ValidateAsync(stream, "file.pdf");
        Assert.True(result.IsValid, result.Error);
        Assert.Equal(2, result.PageCount);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task RejectsOversizedNonSeekableStream()
    {
        var service = CreateService(3);
        using var stream = new NonSeekableStream([1, 2, 3, 4]);
        Assert.Contains("size", (await service.ValidateAsync(stream, "file.pdf")).Error!);
    }

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
