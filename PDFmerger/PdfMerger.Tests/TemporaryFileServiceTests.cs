using Microsoft.Extensions.Options;
using PdfMerger.Web;
using PdfMerger.Web.Services;

namespace PdfMerger.Tests;

public class TemporaryFileServiceTests
{
    [Fact]
    public async Task SelectionSupportsAdditionalUploadsRemovalAndClear()
    {
        var service = new TemporaryFileService(Options.Create(new PdfMergerOptions()));
        var session = service.CreateSession();
        var other = service.CreateSession();
        var first = await service.SaveAsync(session, "a.pdf", new MemoryStream([1]));
        var second = await service.SaveAsync(session, "b.pdf", new MemoryStream([2]));
        Assert.Empty(await service.GetDocumentsAsync(other));
        Assert.False(await service.DeleteAsync(other, first.Id));
        Assert.True(await service.DeleteAsync(session, first.Id));
        var third = await service.SaveAsync(session, "c.pdf", new MemoryStream([3]));
        var documents = await service.GetDocumentsAsync(session);
        Assert.Equal(new[] { second.Id, third.Id }, documents.Select(file => file.Id));
        Assert.Equal(new[] { 0, 1 }, documents.Select(file => file.SortOrder));
        documents[0].OriginalFileName = "changed";
        Assert.Equal("b.pdf", (await service.GetDocumentsAsync(session))[0].OriginalFileName);
        await service.ClearAsync(session);
        Assert.Empty(await service.GetDocumentsAsync(session));
        Assert.Null(await service.OpenReadAsync(session, third.Id));
        var again = await service.SaveAsync(session, "new.pdf", new MemoryStream([4]));
        Assert.True(await service.DeleteAsync(session, again.Id));
    }

    [Fact]
    public async Task ConcurrentUploadsCannotExceedSessionLimits()
    {
        var service = new TemporaryFileService(Options.Create(new PdfMergerOptions
        {
            MaximumFiles = 2, MaximumFileSizeBytes = 3, MaximumCombinedSizeBytes = 3
        }));
        var session = service.CreateSession();
        async Task<bool> Upload()
        {
            try { await service.SaveAsync(session, "a.pdf", new MemoryStream([1, 2])); return true; }
            catch (InvalidOperationException) { return false; }
        }
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Upload()));
        Assert.Single(results, success => success);
        Assert.Single(await service.GetDocumentsAsync(session));
        await service.ClearAsync(session);
    }

    [Fact]
    public async Task UploadsAreIsolatedAndCanBeReadAndDeleted()
    {
        var service = new TemporaryFileService(Options.Create(new PdfMergerOptions()));
        var first = service.CreateSession();
        var second = service.CreateSession();
        var file = await service.SaveAsync(first, @"..\unsafe/one.pdf", new MemoryStream([1, 2, 3]));
        var other = await service.SaveAsync(first, "one.pdf", new MemoryStream([4]));
        Assert.NotEqual(file.Id, other.Id);
        Assert.Equal("one.pdf", file.OriginalFileName);
        Assert.Null(await service.OpenReadAsync(second, file.Id));
        var result = await service.OpenReadAsync(first, file.Id);
        Assert.NotNull(result);
        await using (var stream = result.Value.Content)
        {
            Assert.Equal(1, stream.ReadByte());
        }
        Assert.True(await service.DeleteAsync(first, file.Id));
        Assert.Null(await service.OpenReadAsync(first, file.Id));
        Assert.True(await service.DeleteAsync(first, other.Id));
    }

    [Fact]
    public async Task LimitsAreEnforcedAndFailedUploadsDoNotConsumeCapacity()
    {
        var service = new TemporaryFileService(Options.Create(new PdfMergerOptions
        {
            MaximumFiles = 2, MaximumFileSizeBytes = 3, MaximumCombinedSizeBytes = 4
        }));
        var session = service.CreateSession();
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(session, "large.pdf", new MemoryStream(new byte[4])));
        var first = await service.SaveAsync(session, "a.pdf", new MemoryStream(new byte[3]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(session, "b.pdf", new MemoryStream(new byte[2])));
        var second = await service.SaveAsync(session, "b.pdf", new MemoryStream(new byte[1]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveAsync(session, "c.pdf", new MemoryStream()));
        Assert.True(await service.DeleteAsync(session, first.Id));
        Assert.True(await service.DeleteAsync(session, second.Id));
    }
}

