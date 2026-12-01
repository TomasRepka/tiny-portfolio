using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfMerger.Web;
using PdfMerger.Web.Pages;
using PdfMerger.Web.Services;
using PdfSharp;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace PdfMerger.Tests;

public class MergeHandlerTests
{
    [Fact]
    public async Task StreamsPdfAndKeepsUploadsAfterSuccessAndFailure()
    {
        PdfSharpLicense.SetAgplLicense();
        var options = Options.Create(new PdfMergerOptions());
        var storage = new TemporaryFileService(options);
        var session = storage.CreateSession();
        using var document = new PdfDocument();
        document.AddPage();
        using var buffer = new MemoryStream();
        document.Save(buffer, false);
        buffer.Position = 0;
        var first = await storage.SaveAsync(session, "a.pdf", buffer);
        buffer.Position = 0;
        var second = await storage.SaveAsync(session, "b.pdf", buffer);
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"PdfMerger.Session={session:N}";
        var page = new IndexModel(storage, new PdfValidationService(options), options, NullLogger<IndexModel>.Instance)
        { PageContext = new PageContext { HttpContext = context } };
        var merger = new PdfMergeService(storage, options);
        var failure = await page.OnPostMergeAsync([first.Id, Guid.NewGuid()], "out.pdf", merger, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(failure);
        Assert.Equal(2, (await storage.GetDocumentsAsync(session)).Count);

        var result = Assert.IsType<FileStreamResult>(await page.OnPostMergeAsync([second.Id, first.Id], "out.pdf", merger, CancellationToken.None));
        Assert.Equal("application/pdf", result.ContentType);
        Assert.Equal("out.pdf", result.FileDownloadName);
        var root = (string)typeof(TemporaryFileService).GetField("root", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(storage)!;
        var path = Assert.Single(Directory.GetFiles(Path.Combine(root, "outputs")));
        using (var output = new MemoryStream())
        {
            await result.FileStream.CopyToAsync(output);
            output.Position = 0;
            using var merged = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Equal(2, merged.PageCount);
        }
        await result.FileStream.DisposeAsync();
        Assert.False(System.IO.File.Exists(path));
        Assert.Equal(2, (await storage.GetDocumentsAsync(session)).Count);
        await storage.ClearAsync(session);
    }

    [Fact]
    public async Task RejectsMissingSession()
    {
        var options = Options.Create(new PdfMergerOptions());
        var storage = new TemporaryFileService(options);
        var page = new IndexModel(storage, new PdfValidationService(options), options, NullLogger<IndexModel>.Instance)
        { PageContext = new PageContext { HttpContext = new DefaultHttpContext() } };
        Assert.IsType<BadRequestObjectResult>(await page.OnPostMergeAsync([], null, new PdfMergeService(storage, options), CancellationToken.None));
    }
}
