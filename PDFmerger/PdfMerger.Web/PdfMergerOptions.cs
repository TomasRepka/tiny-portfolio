using Microsoft.Extensions.Options;
using PdfMerger.Web.Services;

namespace PdfMerger.Web;

public sealed class PdfMergerOptions
{
    public const string SectionName = "PdfMerger";
    public const long MultipartOverheadBytes = 1024 * 1024;

    public int MinimumFiles { get; set; } = 2;
    public int MaximumFiles { get; set; } = 50;
    public long MaximumFileSizeBytes { get; set; } = 50L * 1024 * 1024;
    public long MaximumCombinedSizeBytes { get; set; } = 200L * 1024 * 1024;
    public int MaximumConcurrentMerges { get; set; } = 1;
    public TimeSpan TemporaryFileLifetime { get; set; } = TimeSpan.FromMinutes(30);
    public string DefaultFilename { get; set; } = "MergedDocument.pdf";

    public long MultipartRequestLimitBytes => checked(MaximumCombinedSizeBytes + MultipartOverheadBytes);
}

public sealed class PdfMergerOptionsValidator : IValidateOptions<PdfMergerOptions>
{
    public ValidateOptionsResult Validate(string? name, PdfMergerOptions options)
    {
        var errors = new List<string>();
        if (options.MinimumFiles < 2) errors.Add("MinimumFiles must be at least 2.");
        if (options.MaximumFiles < options.MinimumFiles) errors.Add("MaximumFiles must be at least MinimumFiles.");
        if (options.MaximumConcurrentMerges < 1) errors.Add("MaximumConcurrentMerges must be positive.");
        if (options.MaximumFileSizeBytes <= 0) errors.Add("MaximumFileSizeBytes must be positive.");
        if (options.MaximumCombinedSizeBytes < options.MaximumFileSizeBytes) errors.Add("MaximumCombinedSizeBytes must be at least MaximumFileSizeBytes.");
        if (options.MaximumCombinedSizeBytes > long.MaxValue - PdfMergerOptions.MultipartOverheadBytes) errors.Add("MaximumCombinedSizeBytes is too large to allow multipart overhead.");
        if (options.TemporaryFileLifetime <= TimeSpan.Zero) errors.Add("TemporaryFileLifetime must be positive.");
        if (string.IsNullOrWhiteSpace(options.DefaultFilename) || !PdfMergeService.IsSafeFilename(options.DefaultFilename))
            errors.Add("DefaultFilename must be a valid PDF filename without a path.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
