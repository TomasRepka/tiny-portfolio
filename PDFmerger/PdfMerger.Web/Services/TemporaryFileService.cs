using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using PdfMerger.Web.Models;

namespace PdfMerger.Web.Services;

/// <summary>Stores uploads in process-local sessions. Session metadata is not retained across restarts.</summary>
public sealed class TemporaryFileService : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "PdfMerger", Guid.NewGuid().ToString("N"));
    private readonly FileStream instanceLock;
    private readonly object outputGate = new();
    private readonly Dictionary<string, int> activeOutputs = new();
    private readonly ConcurrentDictionary<Guid, Session> sessions = new();
    private readonly PdfMergerOptions options;

    public TemporaryFileService(IOptions<PdfMergerOptions> options)
    {
        this.options = options.Value;
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(root);
        else
            Directory.CreateDirectory(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        instanceLock = new FileStream(Path.Combine(root, ".lock"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Delete);
    }

    public Guid CreateSession()
    {
        while (true)
        {
            var id = Guid.NewGuid();
            if (sessions.TryAdd(id, new Session())) return id;
        }
    }

    public bool HasSession(Guid sessionId) => sessions.ContainsKey(sessionId);

    public async Task<PdfFileInfo> SaveAsync(Guid sessionId, string originalFileName, Stream content, CancellationToken cancellationToken = default)
        => await SaveCoreAsync(sessionId, originalFileName, content, null, cancellationToken);

    public async Task<PdfFileInfo> SaveValidatedAsync(Guid sessionId, string originalFileName, Stream content,
        IPdfValidationService validator, CancellationToken cancellationToken = default)
        => await SaveCoreAsync(sessionId, originalFileName, content, validator, cancellationToken);

    private async Task<PdfFileInfo> SaveCoreAsync(Guid sessionId, string originalFileName, Stream content,
        IPdfValidationService? validator, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(originalFileName);
        ArgumentNullException.ThrowIfNull(content);
        var session = GetSession(sessionId);
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            EnsureCurrent(sessionId, session);
            if (session.Files.Count >= options.MaximumFiles)
                throw new InvalidOperationException("The session has reached its file count limit.");

            var directory = SessionDirectory(sessionId);
            Directory.CreateDirectory(directory);
            Guid id;
            string path;
            FileStream output;
            while (true)
            {
                id = Guid.NewGuid();
                path = DocumentPath(sessionId, id);
                try { output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous); break; }
                catch (IOException) when (File.Exists(path)) { }
            }

            try
            {
                long size = 0;
                await using (output)
                {
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await content.ReadAsync(buffer, cancellationToken)) != 0)
                    {
                        if (read > options.MaximumFileSizeBytes - size || read > options.MaximumCombinedSizeBytes - session.TotalBytes - size)
                            throw new InvalidOperationException("The file or session size limit was exceeded.");
                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                        size += read;
                    }
                }

                var info = new PdfFileInfo
                {
                    Id = id,
                    OriginalFileName = Path.GetFileName(originalFileName.Replace('\\', '/')),
                    FileSizeBytes = size,
                    SortOrder = session.Files.Count == 0 ? 0 : session.Files.Values.Max(file => file.SortOrder) + 1,
                    UploadedAtUtc = DateTimeOffset.UtcNow
                };
                if (validator is not null)
                {
                    await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
                    var validation = await validator.ValidateAsync(input, info.OriginalFileName, cancellationToken);
                    if (!validation.IsValid) throw new PdfUploadValidationException(validation.Error ?? "The PDF is invalid.");
                    info.PageCount = validation.PageCount;
                    info.FileSizeBytes = validation.FileSizeBytes;
                    if (info.FileSizeBytes != size) throw new IOException("Validated file size changed.");
                }
                cancellationToken.ThrowIfCancellationRequested();
                session.Files.Add(id, info);
                session.TotalBytes += size;
                return Copy(info);
            }
            catch
            {
                File.Delete(path);
                throw;
            }
        }
        finally { session.LastActivityUtc = DateTimeOffset.UtcNow; session.Gate.Release(); }
    }

    public async Task<(PdfFileInfo Info, Stream Content)?> OpenReadAsync(Guid sessionId, Guid documentId, CancellationToken cancellationToken = default)
    {
        if (!sessions.TryGetValue(sessionId, out var session)) return null;
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            if (!IsCurrent(sessionId, session)) return null;
            if (!session.Files.TryGetValue(documentId, out var info)) return null;
            var stream = new FileStream(DocumentPath(sessionId, documentId), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous);
            return (Copy(info), stream);
        }
        finally { session.LastActivityUtc = DateTimeOffset.UtcNow; session.Gate.Release(); }
    }

    public async Task<IReadOnlyList<PdfFileInfo>> GetDocumentsAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var session = GetSession(sessionId);
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            EnsureCurrent(sessionId, session);
            return session.Files.Values.OrderBy(file => file.SortOrder).Select(Copy).ToArray();
        }
        finally { session.LastActivityUtc = DateTimeOffset.UtcNow; session.Gate.Release(); }
    }

    public async Task ClearAsync(Guid sessionId, CancellationToken cancellationToken = default)
        => await ClearAndGetDocumentsAsync(sessionId, cancellationToken);

    public async Task<IReadOnlyList<PdfFileInfo>> ClearAndGetDocumentsAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var session = GetSession(sessionId);
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            EnsureCurrent(sessionId, session);
            if (session.ActiveMerges > 0) throw new InvalidOperationException("The selection is being merged.");
            foreach (var file in session.Files.Values.ToArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.Delete(DocumentPath(sessionId, file.Id));
                session.Files.Remove(file.Id);
                session.TotalBytes -= file.FileSizeBytes;
            }
            var directory = SessionDirectory(sessionId);
            if (Directory.Exists(directory)) Directory.Delete(directory);
            return Array.Empty<PdfFileInfo>();
        }
        finally { session.LastActivityUtc = DateTimeOffset.UtcNow; session.Gate.Release(); }
    }

    public async Task<bool> DeleteAsync(Guid sessionId, Guid documentId, CancellationToken cancellationToken = default)
        => await DeleteAndGetDocumentsAsync(sessionId, documentId, cancellationToken) is not null;

    public async Task<IReadOnlyList<PdfFileInfo>?> DeleteAndGetDocumentsAsync(Guid sessionId, Guid documentId, CancellationToken cancellationToken = default)
    {
        if (!sessions.TryGetValue(sessionId, out var session)) return null;
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            if (!IsCurrent(sessionId, session)) return null;
            if (session.ActiveMerges > 0) throw new InvalidOperationException("The selection is being merged.");
            if (!session.Files.TryGetValue(documentId, out var info)) return null;
            File.Delete(DocumentPath(sessionId, documentId));
            session.Files.Remove(documentId);
            session.TotalBytes -= info.FileSizeBytes;
            var order = 0;
            foreach (var remaining in session.Files.Values.OrderBy(file => file.SortOrder))
                remaining.SortOrder = order++;
            return session.Files.Values.OrderBy(file => file.SortOrder).Select(Copy).ToArray();
        }
        finally { session.LastActivityUtc = DateTimeOffset.UtcNow; session.Gate.Release(); }
    }

    private Session GetSession(Guid id) => sessions.TryGetValue(id, out var session)
        ? session : throw new KeyNotFoundException("Upload session was not found.");
    private bool IsCurrent(Guid id, Session session) => sessions.TryGetValue(id, out var current) && ReferenceEquals(current, session);
    private void EnsureCurrent(Guid id, Session session)
    {
        if (!IsCurrent(id, session)) throw new KeyNotFoundException("Upload session was not found.");
    }

    internal async Task<IAsyncDisposable?> BeginMergeAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!sessions.TryGetValue(id, out var session)) return null;
        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            if (!IsCurrent(id, session)) return null;
            session.ActiveMerges++;
            session.LastActivityUtc = DateTimeOffset.UtcNow;
            return new MergeLease(session);
        }
        finally { session.Gate.Release(); }
    }
    internal (string Path, FileStream Stream) CreateOutputFile()
    {
        var directory = Path.Combine(root, "outputs");
        Directory.CreateDirectory(directory);
        while (true)
        {
            var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                lock (outputGate)
                {
                    var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    activeOutputs.Add(path, 1);
                    return (path, stream);
                }
            }
            catch (IOException) when (File.Exists(path)) { }
        }
    }
    internal void ReleaseOutput(string path, bool completed)
    {
        lock (outputGate)
        {
            if (completed && File.Exists(path)) File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            if (activeOutputs.TryGetValue(path, out var count))
            {
                if (count == 1) activeOutputs.Remove(path);
                else activeOutputs[path] = count - 1;
            }
        }
    }

    internal Stream OpenDownload(string path)
    {
        lock (outputGate)
        {
            var directory = Path.Combine(root, "outputs");
            if (Path.GetDirectoryName(path) != directory) throw new IOException("Invalid output reference.");
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            activeOutputs.TryGetValue(path, out var count);
            activeOutputs[path] = count + 1;
            return new DownloadStream(stream, () => ReleaseOutput(path, false));
        }
    }

    internal async Task CleanupAsync(DateTimeOffset now, ILogger logger, CancellationToken cancellationToken)
    {
        var cutoff = now - options.TemporaryFileLifetime;
        foreach (var (id, session) in sessions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await session.Gate.WaitAsync(0, cancellationToken)) continue;
            try
            {
                if (!IsCurrent(id, session) || session.ActiveMerges != 0 || session.LastActivityUtc > cutoff) continue;
                var directory = SessionDirectory(id);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
                sessions.TryRemove(id, out _);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { logger.LogWarning("Could not clean an expired session: {Type}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult); }
            finally { session.Gate.Release(); }
        }
        lock (outputGate)
        {
            var directory = Path.Combine(root, "outputs");
            try
            {
                if (Directory.Exists(directory))
                    foreach (var path in Directory.EnumerateFiles(directory, "*.pdf"))
                    {
                        try { if (!activeOutputs.ContainsKey(path) && File.GetLastWriteTimeUtc(path) <= cutoff.UtcDateTime) File.Delete(path); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        { logger.LogWarning("Could not clean an expired output: {Type}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult); }
                    }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { logger.LogWarning("Could not inspect temporary outputs: {Type}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult); }
        }
        CleanupOldInstances(cutoff, logger, cancellationToken);
    }

    private void CleanupOldInstances(DateTimeOffset cutoff, ILogger logger, CancellationToken cancellationToken)
    {
        var parent = Path.GetDirectoryName(root)!;
        foreach (var directory in Directory.EnumerateDirectories(parent))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (directory == root || !Guid.TryParseExact(Path.GetFileName(directory), "N", out _)) continue;
            FileStream instance;
            try
            {
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) continue;
                instance = new FileStream(Path.Combine(directory, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Delete);
            }
            catch (IOException) { continue; } // Another application instance holds the lock, or the directory disappeared.
            catch (UnauthorizedAccessException ex)
            { logger.LogWarning("Could not lock a temporary instance: {Type}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult); continue; }
            try
            {
                using (instance)
                {
                var entries = Directory.EnumerateFiles(directory, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint });
                if (entries.Where(p => Path.GetFileName(p) != ".lock").Any(p => File.GetLastWriteTimeUtc(p) > cutoff.UtcDateTime)) continue;
                if (Directory.GetLastWriteTimeUtc(directory) > cutoff.UtcDateTime && !entries.Any(p => Path.GetFileName(p) != ".lock")) continue;
                Directory.Delete(directory, true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { logger.LogWarning("Could not clean an abandoned instance: {Type}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult); }
        }
    }
    public void Dispose() => instanceLock.Dispose();
    private string SessionDirectory(Guid id) => Path.Combine(root, id.ToString("N"));
    private string DocumentPath(Guid sessionId, Guid id) => Path.Combine(SessionDirectory(sessionId), id.ToString("N") + ".pdf");
    private static PdfFileInfo Copy(PdfFileInfo info) => new()
    {
        Id = info.Id, OriginalFileName = info.OriginalFileName, FileSizeBytes = info.FileSizeBytes,
        PageCount = info.PageCount, SortOrder = info.SortOrder, UploadedAtUtc = info.UploadedAtUtc
    };
    private sealed class Session
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public Dictionary<Guid, PdfFileInfo> Files { get; } = new();
        public long TotalBytes { get; set; }
        public int ActiveMerges { get; set; }
        public DateTimeOffset LastActivityUtc { get; set; } = DateTimeOffset.UtcNow;
    }

    private sealed class MergeLease(Session session) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await session.Gate.WaitAsync();
            try { session.ActiveMerges--; session.LastActivityUtc = DateTimeOffset.UtcNow; }
            finally { session.Gate.Release(); }
        }
    }

    private sealed class DownloadStream(Stream inner, Action release) : Stream
    {
        private int disposed;
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) => inner.ReadAsync(buffer, token);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref disposed, 1) == 0)
                try { inner.Dispose(); } finally { release(); }
            base.Dispose(disposing);
        }
        public override async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0)
                try { await inner.DisposeAsync(); } finally { release(); }
            GC.SuppressFinalize(this);
        }
    }
}

public sealed class PdfUploadValidationException(string message) : Exception(message);
