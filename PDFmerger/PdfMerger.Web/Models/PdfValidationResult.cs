namespace PdfMerger.Web.Models;

public sealed class PdfValidationResult
{
    public bool IsValid { get; set; }
    public int PageCount { get; set; }
    public long FileSizeBytes { get; set; }
    public string? Error { get; set; }
}
