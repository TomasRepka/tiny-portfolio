using System.Text;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public sealed class JsonFileServiceTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "JsonEditorTests", Guid.NewGuid().ToString("N"));
    private readonly JsonFileService service = new(new JsonValidationService());

    public JsonFileServiceTests() => Directory.CreateDirectory(directory);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoadsUtf8AndPreservesSourceAndFile(bool bom)
    {
        const string source = " \r\n{\"name\": \"é\", \"value\": null}\n";
        var encoding = new UTF8Encoding(bom);
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(source)];
        var path = await WriteFile(bytes);

        var document = await service.LoadAsync(path);

        Assert.True(document.HasDocument);
        Assert.Equal(source, document.SourceText);
        Assert.Equal(path, document.OriginalFilePath);
        Assert.False(document.IsModified);
        Assert.Equal(JsonValidationStatus.Valid, document.Validation.Status);
        Assert.Equal("é", document.Root!["name"]!.GetValue<string>());
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("[]")]
    public async Task LoadsNonObjectRoots(string source)
    {
        var document = await service.LoadAsync(await WriteFile(Encoding.UTF8.GetBytes(source)));
        Assert.True(document.HasDocument);
        Assert.Equal(source, document.SourceText);
        if (source == "null") Assert.Null(document.Root);
        else Assert.Equal(source, document.Root!.ToJsonString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \r\n")]
    [InlineData("{\"a\":1,\"a\":2}")]
    [InlineData("{\"a\":}")]
    public async Task RejectsInvalidAndEmptyFiles(string source)
    {
        var path = await WriteFile(Encoding.UTF8.GetBytes(source));
        var error = await Assert.ThrowsAsync<JsonFileValidationException>(() => service.LoadAsync(path));
        Assert.Equal(JsonValidationStatus.Invalid, error.Validation.Status);
        Assert.NotNull(error.Validation.ErrorMessage);
        Assert.NotNull(error.Validation.LineNumber);
        Assert.Equal(source, await File.ReadAllTextAsync(path));
    }

    [Theory]
    [InlineData("utf16le")]
    [InlineData("utf16be")]
    [InlineData("utf32be")]
    [InlineData("utf16-no-bom")]
    [InlineData("invalid-utf8")]
    public async Task RejectsUnsupportedEncodings(string kind)
    {
        byte[] bytes = kind switch
        {
            "utf16le" => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("{}")],
            "utf16be" => [.. Encoding.BigEndianUnicode.GetPreamble(), .. Encoding.BigEndianUnicode.GetBytes("{}")],
            "utf32be" => [0, 0, 0xfe, 0xff, 0, 0, 0, 0x7b, 0, 0, 0, 0x7d],
            "utf16-no-bom" => Encoding.Unicode.GetBytes("{}"),
            _ => [0xff]
        };
        var path = await WriteFile(bytes);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => service.LoadAsync(path));
        Assert.Contains("encoding", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task MissingFileReportsFileNotFound()
    {
        await Assert.ThrowsAsync<FileNotFoundException>(() => service.LoadAsync(Path.Combine(directory, "missing.json")));
    }

    [Fact]
    public async Task InaccessibleFileReportsIoError()
    {
        var path = await WriteFile(Encoding.UTF8.GetBytes("{}"));
        await using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.ThrowsAnyAsync<IOException>(() => service.LoadAsync(path));
    }

    [Fact]
    public async Task CancelledLoadThrowsOperationCanceledException()
    {
        var path = await WriteFile(Encoding.UTF8.GetBytes("{}"));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.LoadAsync(path, cancellation.Token));
    }

    [Fact]
    public async Task Utf8BomDoesNotHideInvalidUtf8Bytes()
    {
        byte[] bytes = [0xef, 0xbb, 0xbf, 0x22, 0xc3, 0x28, 0x22];
        var path = await WriteFile(bytes);
        await Assert.ThrowsAsync<InvalidDataException>(() => service.LoadAsync(path));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
    }

    [Theory]
    [InlineData("\"text\"")]
    [InlineData("false")]
    [InlineData("-1.234567890123456789e+1000")]
    public async Task LoadsPrimitiveRootsWithoutChangingTheirSource(string source)
    {
        var path = await WriteFile(Encoding.UTF8.GetBytes(source));
        var document = await service.LoadAsync(path);
        Assert.Equal(source, document.SourceText);
        Assert.Equal(source, document.Root!.ToJsonString());
        Assert.False(document.IsModified);
    }

    private async Task<string> WriteFile(byte[] bytes)
    {
        var path = Path.Combine(directory, "input.json");
        await File.WriteAllBytesAsync(path, bytes);
        return path;
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
