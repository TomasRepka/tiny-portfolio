using System.Reflection;
using Microsoft.Extensions.Options;
using PdfMerger.Web;
using PdfMerger.Web.Models;
using PdfMerger.Web.Services;
using PdfSharp;
using PdfSharp.Pdf;
using PdfSharp.Drawing;
using PdfSharp.Pdf.IO;

namespace PdfMerger.Tests;

public class PdfMergeServiceTests
{
    [Fact]
    public async Task BusyMergeIsRejectedAndSlotCanBeReused()
    {
        var options = Options.Create(new PdfMergerOptions());
        using var files = new TemporaryFileService(options);
        var service = new PdfMergeService(files, options);
        var gate = (SemaphoreSlim)typeof(PdfMergeService).GetField("mergeSlots", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(service)!;
        await gate.WaitAsync();
        try
        {
            var request = new MergeRequest { DocumentIds = [Guid.NewGuid(), Guid.NewGuid()] };
            var result = await service.MergeAsync(files.CreateSession(), request);
            Assert.False(result.Success);
            Assert.Contains("busy", result.Error!);
        }
        finally { gate.Release(); }
        var resultAfterRelease = await service.MergeAsync(files.CreateSession(), new MergeRequest { DocumentIds = [Guid.NewGuid(), Guid.NewGuid()] });
        Assert.Contains("session", resultAfterRelease.Error!);
        Assert.Equal(1, gate.CurrentCount);
    }
    [Fact]
    public async Task CorruptedSourceFailsWithoutCreatingOutput()
    {
        PdfSharpLicense.SetAgplLicense();
        var options = Options.Create(new PdfMergerOptions());
        var files = new TemporaryFileService(options);
        var session = files.CreateSession();
        using var pdf = CreatePdf((200, 400));
        var a = await files.SaveAsync(session, "a.pdf", pdf);
        var b = await files.SaveAsync(session, "bad.pdf", new MemoryStream([1, 2, 3]));
        var result = await new PdfMergeService(files, options).MergeAsync(session, new MergeRequest { DocumentIds = [a.Id, b.Id] });
        Assert.False(result.Success);
        Assert.Contains("damaged", result.Error!);
        var root = (string)typeof(TemporaryFileService).GetField("root", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(files)!;
        Assert.False(Directory.Exists(Path.Combine(root, "outputs")));
        await files.ClearAsync(session);
    }

    [Fact]
    public async Task CancelledMergePropagatesCancellation()
    {
        var options = Options.Create(new PdfMergerOptions());
        var files = new TemporaryFileService(options);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new PdfMergeService(files, options).MergeAsync(files.CreateSession(), new MergeRequest(), cancellation.Token));
    }

    [Fact]
    public async Task PreflightRejectsInvalidRequestsAndMissingFiles()
    {
        PdfSharpLicense.SetAgplLicense();
        var settings = new PdfMergerOptions { MaximumFiles = 2 };
        var options = Options.Create(settings);
        var files = new TemporaryFileService(options);
        var session = files.CreateSession();
        using var pdf = CreatePdf((200, 400));
        var a = await files.SaveAsync(session, "a.pdf", pdf);
        pdf.Position = 0;
        var b = await files.SaveAsync(session, "b.pdf", pdf);
        var service = new PdfMergeService(files, options);
        async Task<MergeResult> Merge(Guid[] ids, string filename = "output.pdf") =>
            await service.MergeAsync(session, new MergeRequest { DocumentIds = ids, RequestedOutputFilename = filename });

        Assert.Contains("at least two", (await Merge([a.Id])).Error!);
        Assert.Contains("maximum document", (await Merge([a.Id, b.Id, Guid.NewGuid()])).Error!);
        Assert.Contains("more than once", (await Merge([a.Id, a.Id])).Error!);
        Assert.Contains("session", (await Merge([a.Id, Guid.NewGuid()])).Error!);
        foreach (var name in new[] { "../out.pdf", "out.txt", ".pdf", "CON.pdf" })
            Assert.Contains("filename", (await Merge([a.Id, b.Id], name)).Error!);

        settings.MaximumCombinedSizeBytes = a.FileSizeBytes + b.FileSizeBytes - 1;
        Assert.Contains("combined input size", (await Merge([a.Id, b.Id])).Error!);
        settings.MaximumCombinedSizeBytes = long.MaxValue;
        var root = (string)typeof(TemporaryFileService).GetField("root", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(files)!;
        File.Delete(Path.Combine(root, session.ToString("N"), b.Id.ToString("N") + ".pdf"));
        Assert.Contains("could not be read", (await Merge([a.Id, b.Id])).Error!);
        await files.ClearAsync(session);
    }

    [Fact]
    public async Task EmptyFilenameUsesDefault()
    {
        PdfSharpLicense.SetAgplLicense();
        var options = Options.Create(new PdfMergerOptions());
        var files = new TemporaryFileService(options);
        var session = files.CreateSession();
        using var pdf = CreatePdf((200, 400));
        var a = await files.SaveAsync(session, "a.pdf", pdf);
        pdf.Position = 0;
        var b = await files.SaveAsync(session, "b.pdf", pdf);
        var result = await new PdfMergeService(files, options).MergeAsync(session, new MergeRequest { DocumentIds = [a.Id, b.Id] });
        Assert.True(result.Success, result.Error);
        Assert.Equal("MergedDocument.pdf", result.OutputFilename);
        var path = (string)typeof(MergeResult).GetProperty("OutputFileReference", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result)!;
        File.Delete(path);
        await files.ClearAsync(session);
    }

    private static MemoryStream CreatePdf(params (double Width, double Height)[] sizes)
    {
        using var doc = new PdfDocument();
        foreach (var (width, height) in sizes)
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(width);
            page.Height = XUnit.FromPoint(height);
        }
        var stream = new MemoryStream();
        doc.Save(stream, false);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public async Task MergePreservesDocumentAndPageOrderAndDimensions()
    {
        PdfSharpLicense.SetAgplLicense();
        var options = Options.Create(new PdfMergerOptions());
        var files = new TemporaryFileService(options);
        var session = files.CreateSession();
        using var a = CreatePdf((200, 400), (300, 500));
        using var b = CreatePdf((600, 250));
        var first = await files.SaveAsync(session, "a.pdf", a);
        var second = await files.SaveAsync(session, "b.pdf", b);
        var service = new PdfMergeService(files, options);
        var result = await service.MergeAsync(session, new MergeRequest { DocumentIds = [second.Id, first.Id], RequestedOutputFilename = "out.pdf" });
        Assert.True(result.Success, result.Error);
        Assert.Equal(3, result.TotalPageCount);
        var path = (string)typeof(MergeResult).GetProperty("OutputFileReference", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(result)!;
        try
        {
            Assert.Equal(new FileInfo(path).Length, result.OutputFileSizeBytes);
            using var merged = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            Assert.Equal(new[] { 600d, 200d, 300d }, Enumerable.Range(0, merged.PageCount).Select(i => merged.Pages[i].Width.Point));
            Assert.Equal(new[] { 250d, 400d, 500d }, Enumerable.Range(0, merged.PageCount).Select(i => merged.Pages[i].Height.Point));
        }
        finally { File.Delete(path); await files.ClearAsync(session); }
    }

    [Fact]
    public async Task MergeRejectsDocumentsFromAnotherSession()
    {
        PdfSharpLicense.SetAgplLicense();
        var options = Options.Create(new PdfMergerOptions());
        var files = new TemporaryFileService(options);
        var firstSession = files.CreateSession();
        var secondSession = files.CreateSession();
        using var pdf = CreatePdf((200, 400));
        var file = await files.SaveAsync(firstSession, "a.pdf", pdf);
        pdf.Position = 0;
        var other = await files.SaveAsync(secondSession, "b.pdf", pdf);
        var result = await new PdfMergeService(files, options).MergeAsync(firstSession, new MergeRequest { DocumentIds = [file.Id, other.Id] });
        Assert.False(result.Success);
        Assert.Contains("session", result.Error!);
        await files.ClearAsync(firstSession);
        await files.ClearAsync(secondSession);
    }
}

