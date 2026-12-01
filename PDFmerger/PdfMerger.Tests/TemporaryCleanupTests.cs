using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfMerger.Web;
using PdfMerger.Web.Services;

namespace PdfMerger.Tests;

public class TemporaryCleanupTests
{
    private static string Root(TemporaryFileService files) => (string)typeof(TemporaryFileService)
        .GetField("root", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(files)!;

    [Fact]
    public async Task CleanupDoesNotRemoveAnUploadInProgress()
    {
        using var files = new TemporaryFileService(Options.Create(new PdfMergerOptions()));
        var session = files.CreateSession();
        using var input = new PausedStream();
        var upload = files.SaveAsync(session, "a.pdf", input);
        await input.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await files.CleanupAsync(DateTimeOffset.UtcNow.AddHours(1), NullLogger.Instance, CancellationToken.None);
        Assert.True(files.HasSession(session));
        input.Continue.SetResult();
        var saved = await upload;
        var opened = await files.OpenReadAsync(session, saved.Id);
        Assert.NotNull(opened);
        await opened.Value.Content.DisposeAsync();
        await files.ClearAsync(session);
    }

    [Fact]
    public async Task RemovalAndClearCannotDeleteFilesDuringMerge()
    {
        using var files = new TemporaryFileService(Options.Create(new PdfMergerOptions()));
        var session = files.CreateSession();
        var document = await files.SaveAsync(session, "a.pdf", new MemoryStream([1]));
        var lease = await files.BeginMergeAsync(session, CancellationToken.None);
        Assert.NotNull(lease);
        await Assert.ThrowsAsync<InvalidOperationException>(() => files.DeleteAsync(session, document.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => files.ClearAsync(session));
        await lease.DisposeAsync();
        Assert.True(await files.DeleteAsync(session, document.Id));
    }

    private sealed class PausedStream : MemoryStream
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool first = true;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!first) return 0;
            first = false;
            Started.SetResult();
            await Continue.Task.WaitAsync(cancellationToken);
            buffer.Span[0] = 1;
            return 1;
        }
    }

    [Fact]
    public async Task ExpirySkipsActiveMergeAndDownloadAndRemovesExpiredFiles()
    {
        using var files = new TemporaryFileService(Options.Create(new PdfMergerOptions()));
        var session = files.CreateSession();
        var file = await files.SaveAsync(session, "a.pdf", new MemoryStream([1]));
        var merge = await files.BeginMergeAsync(session, CancellationToken.None);
        Assert.NotNull(merge);
        var output = files.CreateOutputFile();
        await output.Stream.WriteAsync(new byte[] { 1 });
        var future = DateTimeOffset.UtcNow.AddHours(1);
        await files.CleanupAsync(future, NullLogger.Instance, CancellationToken.None);
        Assert.True(files.HasSession(session));
        Assert.True(File.Exists(output.Path));
        await output.Stream.DisposeAsync();
        files.ReleaseOutput(output.Path, true);
        using var download = files.OpenDownload(output.Path);
        await files.CleanupAsync(future, NullLogger.Instance, CancellationToken.None);
        Assert.True(files.HasSession(session));
        Assert.Equal(1, download.ReadByte());
        download.Dispose();
        Assert.False(File.Exists(output.Path));
        await merge.DisposeAsync();
        await files.CleanupAsync(future, NullLogger.Instance, CancellationToken.None);
        Assert.False(files.HasSession(session));
        Assert.Null(await files.OpenReadAsync(session, file.Id));
        var stale = files.CreateOutputFile();
        await stale.Stream.DisposeAsync();
        files.ReleaseOutput(stale.Path, true);
        await files.CleanupAsync(future, NullLogger.Instance, CancellationToken.None);
        Assert.False(File.Exists(stale.Path));
    }

    [Fact]
    public async Task OldInstancesAreCleanedOnlyAfterTheirLockIsReleased()
    {
        var options = Options.Create(new PdfMergerOptions());
        using var current = new TemporaryFileService(options);
        var old = new TemporaryFileService(options);
        var oldRoot = Root(old);
        var artifact = Path.Combine(oldRoot, "abandoned.pdf");
        await File.WriteAllTextAsync(artifact, "old");
        File.SetLastWriteTimeUtc(artifact, DateTime.UtcNow.AddHours(-2));
        await current.CleanupAsync(DateTimeOffset.UtcNow, NullLogger.Instance, CancellationToken.None);
        Assert.True(File.Exists(artifact));
        old.Dispose();
        await current.CleanupAsync(DateTimeOffset.UtcNow, NullLogger.Instance, CancellationToken.None);
        Assert.False(Directory.Exists(oldRoot));
    }
}
