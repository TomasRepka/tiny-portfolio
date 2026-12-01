using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfMerger.Web;
using PdfMerger.Web.Pages;
using PdfMerger.Web.Services;

namespace PdfMerger.Tests;

public class SelectionHandlerTests
{
    [Fact]
    public async Task RemoveAndClearReturnUpdatedSelectionAndRejectOtherSessions()
    {
        var options = Options.Create(new PdfMergerOptions());
        var storage = new TemporaryFileService(options);
        var session = storage.CreateSession();
        var other = storage.CreateSession();
        var first = await storage.SaveAsync(session, "first.pdf", new MemoryStream([1, 2]));
        var second = await storage.SaveAsync(session, "second.pdf", new MemoryStream([3]));
        var foreign = await storage.SaveAsync(other, "foreign.pdf", new MemoryStream([4]));
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"PdfMerger.Session={session:N}";
        var page = new IndexModel(storage, new PdfValidationService(options), options, NullLogger<IndexModel>.Instance)
        { PageContext = new PageContext { HttpContext = context } };
        Assert.IsType<NotFoundObjectResult>(await page.OnPostRemoveAsync(foreign.Id, CancellationToken.None));
        var foreignFile = await storage.OpenReadAsync(other, foreign.Id);
        Assert.NotNull(foreignFile);
        await foreignFile.Value.Content.DisposeAsync();
        var removed = Assert.IsType<JsonResult>(await page.OnPostRemoveAsync(first.Id, CancellationToken.None));
        using var removedJson = JsonDocument.Parse(JsonSerializer.Serialize(removed.Value));
        Assert.Equal(1, removedJson.RootElement.GetProperty("totalDocuments").GetInt32());
        Assert.Equal(1, removedJson.RootElement.GetProperty("totalSizeBytes").GetInt64());
        Assert.Equal(second.Id, removedJson.RootElement.GetProperty("documents")[0].GetProperty("Id").GetGuid());
        Assert.Null(await storage.OpenReadAsync(session, first.Id));
        var cleared = Assert.IsType<JsonResult>(await page.OnPostClearAsync(CancellationToken.None));
        using var clearedJson = JsonDocument.Parse(JsonSerializer.Serialize(cleared.Value));
        Assert.Equal(0, clearedJson.RootElement.GetProperty("totalDocuments").GetInt32());
        Assert.Equal(0, clearedJson.RootElement.GetProperty("totalPages").GetInt64());
        Assert.Null(await storage.OpenReadAsync(session, second.Id));
        await storage.ClearAsync(other);
    }
}
