using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

namespace JsonEditor.Core;

/// <summary>Loads and saves UTF-8 JSON files.</summary>
public sealed class JsonFileService : IJsonFileService
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly IJsonValidationService validationService;

    public JsonFileService(IJsonValidationService validationService)
    {
        this.validationService = validationService ?? throw new ArgumentNullException(nameof(validationService));
    }

    public async Task<JsonDocumentState> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return await Task.Run(() => LoadBytes(path, bytes, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private JsonDocumentState LoadBytes(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        // UTF-16/32 byte order marks must not be interpreted as UTF-8.
        if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }) ||
            bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }) ||
            bytes.AsSpan().StartsWith(new byte[] { 0x00, 0x00, 0xFE, 0xFF }))
            throw new InvalidDataException("Unsupported encoding. JSON files must use UTF-8.");

        var offset = bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? 3 : 0;
        string source;
        try
        {
            source = StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Unsupported encoding or invalid UTF-8 in JSON file.", exception);
        }

        // Raw NUL is never legal JSON and is a common indicator of BOM-less UTF-16/32.
        if (source.Contains('\0'))
            throw new InvalidDataException("Unsupported encoding or invalid NUL character in JSON file; UTF-8 is required.");

        var validation = validationService.Validate(source, cancellationToken);
        if (validation.Status != JsonValidationStatus.Valid)
            throw new JsonFileValidationException(validation);

        cancellationToken.ThrowIfCancellationRequested();
        var root = JsonNode.Parse(source, documentOptions: new JsonDocumentOptions
        {
            MaxDepth = JsonValidationService.MaximumNestingDepth
        });
        cancellationToken.ThrowIfCancellationRequested();
        var document = new JsonDocumentState { OriginalFilePath = path };
        document.SetValidDocument(root, source);
        cancellationToken.ThrowIfCancellationRequested();
        document.RecordFileBaseline(path, SHA256.HashData(bytes), source);
        cancellationToken.ThrowIfCancellationRequested();
        return document;
    }

    public Task SaveAsync(JsonDocumentState document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.OriginalFilePath is null)
            throw new InvalidOperationException("The document has no file path. Use Save As.");
        return SaveAsAsync(document, document.OriginalFilePath, cancellationToken);
    }

    public async Task SaveAsAsync(JsonDocumentState document, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        var source = document.SourceText;
        var baselinePath = document.FileBaselinePath;
        var baselineHash = document.FileBaselineHash;
        // Resume on the caller's context before raising document change notifications.
        var hash = await Task.Run(() => WriteSnapshotAsync(path, source, baselinePath, baselineHash, cancellationToken), cancellationToken);
        document.RecordFileBaseline(path, hash, source);
    }

    private async Task<byte[]> WriteSnapshotAsync(string path, string source, string? baselinePath, byte[]? baselineHash, CancellationToken cancellationToken)
    {
        var validation = validationService.Validate(source, cancellationToken);
        if (validation.Status != JsonValidationStatus.Valid)
            throw new JsonFileValidationException(validation);

        var fullPath = Path.GetFullPath(path);
        var sameFile = baselinePath is not null &&
            string.Equals(fullPath, baselinePath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        var bytes = StrictUtf8.GetBytes(source);
        var hash = SHA256.HashData(bytes);
        var directory = Path.GetDirectoryName(fullPath)!;
        var temporaryPath = Path.Combine(directory, $".jsoneditor-{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                created = true;
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            if (sameFile)
            {
                byte[] current;
                try { current = await File.ReadAllBytesAsync(fullPath, cancellationToken).ConfigureAwait(false); }
                catch (FileNotFoundException exception)
                {
                    throw new JsonFileConflictException(exception);
                }
                if (!SHA256.HashData(current).AsSpan().SequenceEqual(baselineHash))
                    throw new JsonFileConflictException();
                if ((File.GetAttributes(fullPath) & FileAttributes.ReadOnly) != 0)
                    throw new JsonReadOnlyException();
            }
            cancellationToken.ThrowIfCancellationRequested();
            // Moving within the same directory avoids exposing a partially written destination.
            // An unrelated existing Save As target is never replaced.
            try { File.Move(temporaryPath, fullPath, overwrite: sameFile); }
            catch (IOException exception) when (!sameFile && File.Exists(fullPath)) { throw new JsonDestinationExistsException(exception); }
            created = false;
            return hash;
        }
        finally
        {
            if (created)
            {
                try { File.Delete(temporaryPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
