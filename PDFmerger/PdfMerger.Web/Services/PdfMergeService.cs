using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using PdfMerger.Web.Models;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace PdfMerger.Web.Services;

public sealed class PdfMergeService(TemporaryFileService files, IOptions<PdfMergerOptions> options, ILogger<PdfMergeService>? logger = null) : IPdfMergeService
{
    private readonly SemaphoreSlim mergeSlots = new(options.Value.MaximumConcurrentMerges, options.Value.MaximumConcurrentMerges);

    public async Task<MergeResult> MergeAsync(Guid sessionId, MergeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var ids = request.DocumentIds?.ToArray();
        if (ids is null || ids.Length < Math.Max(2, options.Value.MinimumFiles))
            return Failed("Select at least two documents to merge.");
        if (ids.Length > options.Value.MaximumFiles)
            return Failed("The maximum document count was exceeded.");
        if (ids.Distinct().Count() != ids.Length)
            return Failed("A document cannot be selected more than once.");

        var filename = string.IsNullOrWhiteSpace(request.RequestedOutputFilename)
            ? options.Value.DefaultFilename : request.RequestedOutputFilename;
        if (!IsSafeFilename(filename))
            return Failed("The output filename must be a valid PDF filename without a path.");

        if (!await mergeSlots.WaitAsync(0, cancellationToken))
            return Failed("The server is busy merging another document. Please try again shortly.");

        var streams = new List<Stream>();
        var sources = new List<PdfDocument>();
        string? outputPath = null;
        IAsyncDisposable? sessionLease = null;
        var log = logger ?? NullLogger<PdfMergeService>.Instance;
        var stage = "opening source files";
        try
        {
            sessionLease = await files.BeginMergeAsync(sessionId, cancellationToken);
            if (sessionLease is null) return Failed("The upload session was not found.");
            long combinedSize = 0;
            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var file = await files.OpenReadAsync(sessionId, id, cancellationToken);
                if (file is null) return Failed("A selected document was not found in this session.");
                var stream = file.Value.Content;
                streams.Add(stream);
                if (!stream.CanRead) return Failed("A selected document cannot be read.");
                var length = stream.Length;
                if (length > options.Value.MaximumCombinedSizeBytes - combinedSize)
                    return Failed("The combined input size exceeds the allowed limit.");
                combinedSize += length;
            }

            using var output = new PdfDocument();
            long expectedPageCount = 0;
            stage = "importing PDF pages";
            foreach (var stream in streams)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var source = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
                sources.Add(source);
                expectedPageCount = checked(expectedPageCount + source.PageCount);
                for (var page = 0; page < source.PageCount; page++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    output.AddPage(source.Pages[page]);
                }
            }
            if (output.PageCount == 0) return Failed("The selected documents contain no pages.");
            var pageCount = output.PageCount;
            if (pageCount != expectedPageCount)
            {
                log.LogError("Imported page count mismatch: expected {Expected}, actual {Actual}.", expectedPageCount, pageCount);
                return Failed("The merged document could not be verified.");
            }

            stage = "saving the output";
            var destination = files.CreateOutputFile();
            outputPath = destination.Path;
            long size;
            await using (var stream = destination.Stream)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.Save(stream, false);
                await stream.FlushAsync(cancellationToken);
                size = stream.Length;
            }
            cancellationToken.ThrowIfCancellationRequested();
            stage = "verifying the output";
            using (var verification = PdfReader.Open(outputPath, PdfDocumentOpenMode.Import))
            {
                if (verification.PageCount != expectedPageCount)
                {
                    log.LogError("Saved page count mismatch: expected {Expected}, actual {Actual}.", expectedPageCount, verification.PageCount);
                    return Failed("The merged document could not be verified.");
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            var result = new MergeResult
            {
                Success = true, OutputFilename = filename, TotalPageCount = pageCount,
                OutputFileSizeBytes = size, OutputFileReference = outputPath
            };
            files.ReleaseOutput(outputPath, true);
            outputPath = null;
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            log.LogInformation("PDF merge cancelled while {Stage}.", stage);
            throw;
        }
        catch (Exception ex)
        {
            // Parser exception messages may contain document data; log only type and error code.
            log.LogError("PDF merge failed while {Stage}: {ExceptionType}, HRESULT {HResult}.", stage, ex.GetType().FullName, ex.HResult);
            if (ex is IOException io && (io.HResult & 0xffff) is 0x70 or 0x27 or 28)
                return Failed("There is not enough storage space to complete the merge.");
            if (ex is IOException or UnauthorizedAccessException)
                return Failed("A file could not be read or the merged document could not be saved.");
            return Failed("The selected documents could not be merged. A PDF may be damaged or unsupported.");
        }
        finally
        {
            try
            {
            foreach (var document in sources)
            {
                try { document.Dispose(); }
                catch (Exception ex) { log.LogWarning("Failed to dispose a source PDF: {ExceptionType}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult); }
            }
            foreach (var stream in streams)
            {
                try { await stream.DisposeAsync(); }
                catch (Exception ex) { log.LogWarning("Failed to close a source stream: {ExceptionType}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult); }
            }
            if (outputPath is not null)
            {
                try { File.Delete(outputPath); }
                catch (Exception ex) { log.LogError("Failed to delete an incomplete merge output: {ExceptionType}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult); }
                finally { files.ReleaseOutput(outputPath, false); }
            }
            if (sessionLease is not null) await sessionLease.DisposeAsync();
            }
            finally { mergeSlots.Release(); }
        }
    }

    private static MergeResult Failed(string message) => new() { Error = message };

    internal static bool IsSafeFilename(string filename)
    {
        if (filename.Length > 255 || filename != filename.Trim() || filename.Length <= 4 ||
            filename.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 ||
            filename.Any(char.IsControl) || !filename.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return false;
        var stem = filename[..^4];
        if (string.IsNullOrWhiteSpace(stem) || stem.EndsWith('.') || stem.EndsWith(' ')) return false;
        var baseName = stem.Split('.')[0];
        return !new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }
            .Contains(baseName, StringComparer.OrdinalIgnoreCase);
    }
}

