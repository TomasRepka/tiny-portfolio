using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using PdfMerger.Web.Models;
using PdfMerger.Web.Services;

namespace PdfMerger.Web.Pages;

[AutoValidateAntiforgeryToken]
public class IndexModel(TemporaryFileService files, IPdfValidationService validator,
    IOptions<PdfMergerOptions> options, ILogger<IndexModel> logger) : PageModel
{
    private const string SessionCookie = "PdfMerger.Session";

    public IReadOnlyList<PdfFileInfo> Documents { get; private set; } = [];
    public string DefaultFilename => options.Value.DefaultFilename;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (TryGetSession(out var sessionId))
            Documents = await files.GetDocumentsAsync(sessionId, cancellationToken);
    }

    public async Task<IActionResult> OnPostRemoveAsync(Guid documentId, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || documentId == Guid.Empty) return BadRequest(new { error = "Select a valid document." });
        if (!TryGetSession(out var sessionId))
            return BadRequest(new { error = "Your upload session was not found. Please upload your files again." });
        try
        {
            var documents = await files.DeleteAndGetDocumentsAsync(sessionId, documentId, cancellationToken);
            return documents is null ? NotFound(new { error = "The selected document was not found in this session." }) : Selection(documents);
        }
        catch (InvalidOperationException) { return new ConflictObjectResult(new { error = "Wait for the current merge to finish." }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError("Removing an upload failed: {ExceptionType}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult);
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "The document could not be removed." });
        }
    }

    public async Task<IActionResult> OnPostClearAsync(CancellationToken cancellationToken)
    {
        if (!TryGetSession(out var sessionId))
            return BadRequest(new { error = "Your upload session was not found. Please upload your files again." });
        try
        {
            return Selection(await files.ClearAndGetDocumentsAsync(sessionId, cancellationToken));
        }
        catch (InvalidOperationException) { return new ConflictObjectResult(new { error = "Wait for the current merge to finish." }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError("Clearing uploads failed: {ExceptionType}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult);
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "The selection could not be fully cleared. Please try again." });
        }
    }

    private JsonResult Selection(IReadOnlyList<PdfFileInfo> documents) => new(new
    {
        documents,
        totalDocuments = documents.Count,
        totalSizeBytes = documents.Sum(document => document.FileSizeBytes),
        totalPages = documents.Sum(document => (long)document.PageCount)
    });

    public async Task<IActionResult> OnPostUploadAsync(List<IFormFile>? uploads, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || uploads is null || uploads.Count == 0)
            return BadRequest(new { error = "Select at least one PDF file." });
        if (uploads.Count > options.Value.MaximumFiles)
            return BadRequest(new { error = "The maximum document count was exceeded." });

        var sessionId = GetOrCreateSession();
        var accepted = new List<PdfFileInfo>();
        var errors = new List<UploadError>();
        foreach (var upload in uploads)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filename = Path.GetFileName((upload.FileName ?? string.Empty).Replace('\\', '/'));
            if (upload.Length <= 0)
            {
                errors.Add(new(filename, "The file is empty."));
                continue;
            }
            if (!filename.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(new(filename, "The file must have a .pdf extension."));
                continue;
            }
            if (upload.Length > options.Value.MaximumFileSizeBytes)
            {
                errors.Add(new(filename, "The file exceeds the maximum allowed size."));
                continue;
            }

            try
            {
                await using var input = upload.OpenReadStream();
                var saved = await files.SaveValidatedAsync(sessionId, filename, input, validator, cancellationToken);
                accepted.Add(saved);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (PdfUploadValidationException ex) { errors.Add(new(filename, ex.Message)); }
            catch (InvalidOperationException)
            {
                errors.Add(new(filename, "The upload exceeds the file count or size limit for this selection."));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogError("Upload failed: {ExceptionType}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult);
                errors.Add(new(filename, "The file could not be saved or read."));
            }
        }
        return new JsonResult(new { accepted, errors });
    }

    public async Task<IActionResult> OnPostMergeAsync(List<Guid>? documentIds, string? outputFilename,
        [FromServices] IPdfMergeService merger, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest(new { error = "The document selection is invalid." });
        if (!TryGetSession(out var sessionId))
            return BadRequest(new { error = "Your upload session was not found. Please upload your files again." });

        var result = await merger.MergeAsync(sessionId, new MergeRequest
        {
            DocumentIds = documentIds ?? [],
            RequestedOutputFilename = outputFilename ?? string.Empty
        }, cancellationToken);
        if (!result.Success)
            return BadRequest(new { error = result.Error ?? "The documents could not be merged." });

        var path = result.OutputFileReference;
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(result.OutputFilename))
        {
            logger.LogError("Merge service returned an incomplete success result.");
            if (!string.IsNullOrEmpty(path)) DeleteOutput(path);
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "The merged document could not be prepared for download." });
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var stream = files.OpenDownload(path);
            return File(stream, "application/pdf", result.OutputFilename);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            DeleteOutput(path);
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError("Opening merge output failed: {ExceptionType}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult);
            DeleteOutput(path);
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "The merged document could not be prepared for download." });
        }
    }

    private void DeleteOutput(string path)
    {
        try { System.IO.File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError("Deleting merge output failed: {ExceptionType}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult);
        }
    }

    private bool TryGetSession(out Guid id)
    {
        id = Guid.Empty;
        return Request.Cookies.TryGetValue(SessionCookie, out var value) &&
            Guid.TryParseExact(value, "N", out id) && files.HasSession(id);
    }

    private Guid GetOrCreateSession()
    {
        if (TryGetSession(out var id))
            return id;
        var sessionId = files.CreateSession();
        Response.Cookies.Append(SessionCookie, sessionId.ToString("N"), new CookieOptions
        {
            HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Strict, Secure = Request.IsHttps, Path = "/"
        });
        return sessionId;
    }

    private sealed record UploadError(string FileName, string Error);
}
