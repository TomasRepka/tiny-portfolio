using System.Text.Json;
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

namespace PdfMerger.Tests;

public class UploadHandlerTests
{
    [Fact]
    public async Task MixedAndAdditionalUploadsPreserveValidSelection()
    {
        PdfSharpLicense.SetAgplLicense();
        var options = Options.Create(new PdfMergerOptions());
        var storage = new TemporaryFileService(options);
        var validator = new PdfValidationService(options);
        var context = new DefaultHttpContext();
        var page = new IndexModel(storage, validator, options, NullLogger<IndexModel>.Instance)
        { PageContext = new PageContext { HttpContext = context } };
        using var pdf = new PdfDocument();
        pdf.AddPage();
        using var buffer = new MemoryStream();
        pdf.Save(buffer, false);
        var bytes = buffer.ToArray();
        static IFormFile File(byte[] bytes, string name) => new FormFile(new MemoryStream(bytes), 0, bytes.Length, "uploads", name);

        var response = (JsonResult)await page.OnPostUploadAsync([File(bytes, "one.pdf"), File([1, 2, 3], "broken.pdf")], CancellationToken.None);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(response.Value));
        Assert.Equal(1, json.RootElement.GetProperty("accepted").GetArrayLength());
        Assert.Equal(1, json.RootElement.GetProperty("errors").GetArrayLength());
        Assert.Equal(1, json.RootElement.GetProperty("accepted")[0].GetProperty("PageCount").GetInt32());
        var cookie = context.Response.Headers.SetCookie.ToString().Split(';')[0];
        var id = Guid.ParseExact(cookie.Split('=')[1], "N");
        var nextContext = new DefaultHttpContext();
        nextContext.Request.Headers.Cookie = cookie;
        page.PageContext = new PageContext { HttpContext = nextContext };
        var next = (JsonResult)await page.OnPostUploadAsync([File(bytes, "two.pdf")], CancellationToken.None);
        using var nextJson = JsonDocument.Parse(JsonSerializer.Serialize(next.Value));
        Assert.Equal(1, nextJson.RootElement.GetProperty("accepted").GetArrayLength());
        var documents = await storage.GetDocumentsAsync(id);
        Assert.Equal(new[] { "one.pdf", "two.pdf" }, documents.Select(d => d.OriginalFileName));
        Assert.All(documents, d => Assert.Equal(1, d.PageCount));
        await storage.ClearAsync(id);
    }
}
