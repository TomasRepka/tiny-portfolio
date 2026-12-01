using Microsoft.Extensions.Options;
using PdfMerger.Web.Models;
using PdfSharp.Pdf.IO;

namespace PdfMerger.Web.Services;

public sealed class PdfValidationService(IOptions<PdfMergerOptions> options) : IPdfValidationService
{
    public async Task<PdfValidationResult> ValidateAsync(Stream pdfStream, string fileName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pdfStream);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(fileName) || !fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return Invalid("The file must have a .pdf extension.");

        FileStream? temporary = null;
        try
        {
            Stream source;
            long size;
            if (pdfStream.CanSeek && pdfStream.Position == 0)
            {
                size = pdfStream.Length;
                source = pdfStream;
            }
            else
            {
                var settings = new FileStreamOptions
                {
                    Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None,
                    Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose, BufferSize = 81920
                };
                if (!OperatingSystem.IsWindows()) settings.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                temporary = new FileStream(Path.Combine(Path.GetTempPath(), $"pdfmerger-validation-{Guid.NewGuid():N}.tmp"), settings);
                var chunk = new byte[81920];
                size = 0;
                int read;
                while ((read = await pdfStream.ReadAsync(chunk, cancellationToken)) != 0)
                {
                    if (read > options.Value.MaximumFileSizeBytes - size)
                        return Invalid("The file exceeds the maximum allowed size.");
                    await temporary.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
                    size += read;
                }
                temporary.Position = 0;
                source = temporary;
            }
            if (size == 0) return Invalid("The file is empty.");
            if (size > options.Value.MaximumFileSizeBytes) return Invalid("The file exceeds the maximum allowed size.");
            cancellationToken.ThrowIfCancellationRequested();
            var passwordRequired = false;
            try
            {
                using var document = PdfReader.Open(source, PdfDocumentOpenMode.Import, args =>
                {
                    passwordRequired = true;
                    args.Abort = true;
                }, null);
                cancellationToken.ThrowIfCancellationRequested();
                if (passwordRequired) return Invalid("Password-protected PDFs are not supported.");
                if (document is null) return Invalid("The file could not be opened as a PDF.");
                if (document.PageCount == 0) return Invalid("The PDF must contain at least one page.");
                return new PdfValidationResult { IsValid = true, PageCount = document.PageCount, FileSizeBytes = size };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception)
            {
                return Invalid(passwordRequired ? "Password-protected PDFs are not supported." : "The file could not be opened as a valid PDF.");
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        { return Invalid("The file could not be read."); }
        finally
        {
            if (temporary is not null) await temporary.DisposeAsync();
        }
    }

    private static PdfValidationResult Invalid(string error) => new() { Error = error };
}
