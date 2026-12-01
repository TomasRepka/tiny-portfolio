namespace PdfMerger.Web.Models;

public sealed class PdfFileInfo
{
    public Guid Id { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public int PageCount { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset UploadedAtUtc { get; set; }
}
