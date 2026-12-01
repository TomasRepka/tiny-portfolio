using PdfMerger.Web.Models;

namespace PdfMerger.Web.Services;

public interface IPdfMergeService
{
    Task<MergeResult> MergeAsync(Guid sessionId, MergeRequest request, CancellationToken cancellationToken = default);
}
