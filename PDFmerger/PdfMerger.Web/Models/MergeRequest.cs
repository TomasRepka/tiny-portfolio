namespace PdfMerger.Web.Models;

public sealed class MergeRequest
{
    public IReadOnlyList<Guid> DocumentIds { get; set; } = Array.Empty<Guid>();
    public string RequestedOutputFilename { get; set; } = string.Empty;
}
