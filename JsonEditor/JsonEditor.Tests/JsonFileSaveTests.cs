using System.Text;
using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public sealed class JsonFileSaveTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "JsonEditorSaveTests", Guid.NewGuid().ToString("N"));
    private readonly JsonFileService service = new(new JsonValidationService());

    public JsonFileSaveTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task SaveWritesExactValidSourceAndUpdatesBaseline()
    {
        var path = await CreateFile("{\"old\":true}");
        var document = await service.LoadAsync(path);
        const string edited = " \n{ \"é\": 1 }\r\n";
        document.SetValidDocument(JsonNode.Parse(edited), edited, isModified: true);

        await service.SaveAsync(document);

        Assert.Equal(Encoding.UTF8.GetBytes(edited), await File.ReadAllBytesAsync(path));
        Assert.False(document.IsModified);
        Assert.Equal(path, document.OriginalFilePath);
        await service.SaveAsync(document);
    }

    [Fact]
    public async Task SaveAsCreatesFileAndSetsPath()
    {
        var document = new JsonDocumentState();
        document.SetValidDocument(null, "null", isModified: true);
        var path = Path.Combine(directory, "new.json");
        await service.SaveAsAsync(document, path);
        Assert.Equal("null", await File.ReadAllTextAsync(path));
        Assert.Equal(path, document.OriginalFilePath);
        Assert.False(document.IsModified);
        await service.SaveAsync(document);
    }

    [Fact]
    public async Task InvalidSourceDoesNotModifyFileOrState()
    {
        var path = await CreateFile("{}");
        var document = await service.LoadAsync(path);
        document.SetInvalidSource("{", new(JsonValidationStatus.Invalid, "Invalid"));
        await Assert.ThrowsAsync<JsonFileValidationException>(() => service.SaveAsync(document));
        Assert.Equal("{}", await File.ReadAllTextAsync(path));
        Assert.True(document.IsModified);
        Assert.Equal(path, document.OriginalFilePath);
    }

    [Fact]
    public async Task ExternalChangesPreventOverwrite()
    {
        var path = await CreateFile("{}");
        var document = await service.LoadAsync(path);
        document.SetValidDocument(JsonNode.Parse("[1]"), "[1]", true);
        await File.WriteAllTextAsync(path, "[2]");
        await Assert.ThrowsAsync<JsonFileConflictException>(() => service.SaveAsync(document));
        Assert.Equal("[2]", await File.ReadAllTextAsync(path));
        Assert.True(document.IsModified);
        Assert.Empty(Directory.GetFiles(directory, ".jsoneditor-*.tmp"));
    }

    [Fact]
    public async Task SaveAsDoesNotOverwriteExistingUnrelatedFile()
    {
        var original = await CreateFile("{}");
        var document = await service.LoadAsync(original);
        document.SetValidDocument(null, "null", true);
        var target = Path.Combine(directory, "other.json");
        await File.WriteAllTextAsync(target, "[1]");
        await Assert.ThrowsAnyAsync<IOException>(() => service.SaveAsAsync(document, target));
        Assert.Equal("[1]", await File.ReadAllTextAsync(target));
        Assert.Equal(original, document.OriginalFilePath);
        Assert.True(document.IsModified);
        Assert.Empty(Directory.GetFiles(directory, ".jsoneditor-*.tmp"));
    }

    [Fact]
    public async Task ReadOnlyFileIsPreserved()
    {
        var path = await CreateFile("{}");
        var document = await service.LoadAsync(path);
        document.SetValidDocument(null, "null", true);
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
        try
        {
            await Assert.ThrowsAsync<JsonReadOnlyException>(() => service.SaveAsync(document));
            Assert.Equal("{}", await File.ReadAllTextAsync(path));
            Assert.True(document.IsModified);
            Assert.Empty(Directory.GetFiles(directory, ".jsoneditor-*.tmp"));
        }
        finally { File.SetAttributes(path, FileAttributes.Normal); }
    }

    [Fact]
    public async Task LockedDestinationLeavesDocumentAndFileUnchanged()
    {
        var path = await CreateFile("{}");
        var document = await service.LoadAsync(path);
        document.SetValidDocument(null, "null", true);
        await using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => service.SaveAsync(document));
        }
        Assert.Equal("{}", await File.ReadAllTextAsync(path));
        Assert.True(document.IsModified);
        Assert.Empty(Directory.GetFiles(directory, ".jsoneditor-*.tmp"));
    }

    [Fact]
    public async Task CancellationPreservesFileAndState()
    {
        var path = await CreateFile("{}");
        var document = await service.LoadAsync(path);
        document.SetValidDocument(null, "null", true);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SaveAsync(document, cancellation.Token));
        Assert.Equal("{}", await File.ReadAllTextAsync(path));
        Assert.True(document.IsModified);
    }

    [Fact]
    public async Task SameLengthExternalChangeWithRestoredTimestampStillBlocksSave()
    {
        var path = await CreateFile("[1]");
        var document = await service.LoadAsync(path);
        var timestamp = File.GetLastWriteTimeUtc(path);
        document.SetValidDocument(JsonNode.Parse("[3]"), "[3]", true);
        await File.WriteAllTextAsync(path, "[2]");
        File.SetLastWriteTimeUtc(path, timestamp);
        await Assert.ThrowsAsync<JsonFileConflictException>(() => service.SaveAsync(document));
        Assert.Equal("[2]", await File.ReadAllTextAsync(path));
        Assert.Equal("[3]", document.SourceText);
        Assert.True(document.IsModified);
        Assert.Empty(Directory.GetFiles(directory, ".jsoneditor-*.tmp"));
    }

    [Fact]
    public async Task SaveAsToMissingDirectoryLeavesOriginalAndStateUnchanged()
    {
        var original = await CreateFile("{}");
        var document = await service.LoadAsync(original);
        document.SetValidDocument(JsonNode.Parse("[1]"), "[1]", true);
        var target = Path.Combine(directory, "missing", "new.json");
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => service.SaveAsAsync(document, target));
        Assert.Equal("{}", await File.ReadAllTextAsync(original));
        Assert.Equal(original, document.OriginalFilePath);
        Assert.Equal("[1]", document.SourceText);
        Assert.True(document.IsModified);
    }

    [Fact]
    public async Task CancellationDuringValidationDoesNotWriteOrClearModifiedState()
    {
        var path = await CreateFile("{}");
        var document = await service.LoadAsync(path);
        document.SetValidDocument(JsonNode.Parse("[1]"), "[1]", true);
        var validator = new BlockingValidation();
        var saving = new JsonFileService(validator);
        using var cancellation = new CancellationTokenSource();
        var task = saving.SaveAsync(document, cancellation.Token);
        try
        {
            await validator.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();
            validator.Release.Set();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            Assert.Equal("{}", await File.ReadAllTextAsync(path));
            Assert.Equal("[1]", document.SourceText);
            Assert.True(document.IsModified);
            Assert.Empty(Directory.GetFiles(directory, ".jsoneditor-*.tmp"));
        }
        finally { validator.Release.Set(); }
    }

    private sealed class BlockingValidation : IJsonValidationService
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new();
        public JsonValidationResult Validate(string sourceText)
        {
            Started.TrySetResult();
            if (!Release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            return new JsonValidationService().Validate(sourceText);
        }
    }

    private async Task<string> CreateFile(string source)
    {
        var path = Path.Combine(directory, "source.json");
        await File.WriteAllTextAsync(path, source);
        return path;
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
