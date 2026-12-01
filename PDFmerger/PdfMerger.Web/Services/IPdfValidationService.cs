using PdfMerger.Web.Models;

namespace PdfMerger.Web.Services;

public interface IPdfValidationService
{
    Task<PdfValidationResult> ValidateAsync(Stream pdfStream, string fileName, CancellationToken cancellationToken = default);
}
