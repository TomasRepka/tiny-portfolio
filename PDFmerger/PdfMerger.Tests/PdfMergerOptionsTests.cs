using PdfMerger.Web;

namespace PdfMerger.Tests;

public class PdfMergerOptionsTests
{
    private readonly PdfMergerOptionsValidator validator = new();

    [Fact]
    public void DefaultsAreValidAndIncludeMultipartOverhead()
    {
        var options = new PdfMergerOptions();
        Assert.True(validator.Validate(null, options).Succeeded);
        Assert.Equal(201L * 1024 * 1024, options.MultipartRequestLimitBytes);
    }

    [Fact]
    public void InvalidConfigurationIsRejected()
    {
        var options = new PdfMergerOptions
        {
            MinimumFiles = 1,
            MaximumFiles = 0,
            MaximumFileSizeBytes = 0,
            MaximumCombinedSizeBytes = long.MaxValue,
            TemporaryFileLifetime = TimeSpan.Zero,
            DefaultFilename = "../output.pdf"
        };
        var result = validator.Validate(null, options);
        Assert.True(result.Failed);
        Assert.Equal(6, result.Failures!.Count());
    }

    [Fact]
    public void CombinedLimitCannotBeSmallerThanFileLimit()
    {
        var options = new PdfMergerOptions { MaximumCombinedSizeBytes = 1 };
        Assert.True(validator.Validate(null, options).Failed);
    }

    [Theory]
    [InlineData("CON.pdf")]
    [InlineData(".pdf")]
    [InlineData("name .pdf")]
    public void UnsafeDefaultFilenameIsRejected(string filename)
    {
        Assert.True(validator.Validate(null, new PdfMergerOptions { DefaultFilename = filename }).Failed);
    }
}
