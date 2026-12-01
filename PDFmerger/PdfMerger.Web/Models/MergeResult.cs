using System.Text.Json.Serialization;

namespace PdfMerger.Web.Models;

public sealed class MergeResult
{
    public bool Success { get; set; }
    public string? OutputFilename { get; set; }
    public int TotalPageCount { get; set; }
    public long OutputFileSizeBytes { get; set; }
    public string? Error { get; set; }

    [JsonIgnore]
    internal string? OutputFileReference { get; set; }
}
