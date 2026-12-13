using System.IO;
using System.Security;
using JsonEditor.Core;
using JsonEditor.Desktop;

namespace JsonEditor.Desktop.Tests;

public sealed class UserErrorHandlingTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "JsonEditorErrorTests", Guid.NewGuid().ToString("N"));
    private readonly JsonFileService files = new(new JsonValidationService());
    private readonly FakeDialogs dialogs = new();
    public UserErrorHandlingTests() => Directory.CreateDirectory(directory);

    [Theory]
    [InlineData("malformed")]
    [InlineData("duplicate")]
    [InlineData("depth")]
    [InlineData("encoding")]
    [InlineData("missing")]
    public async Task FailedOpenLeavesCurrentDocumentAndFilesUnchanged(string failure)
    {
        var good = Path.Combine(directory, "good.json");
        await File.WriteAllTextAsync(good, "{\"safe\":1}");
        var vm = new MainWindowViewModel(files, dialogs);
        await vm.OpenDroppedFileAsync(good);
        var original = vm.Document;
        var bad = Path.Combine(directory, "bad.json");
        byte[]? content = failure switch
        {
            "malformed" => System.Text.Encoding.UTF8.GetBytes("{\"secret\":}"),
            "duplicate" => System.Text.Encoding.UTF8.GetBytes("{\"secret\":1,\"secret\":2}"),
            "depth" => System.Text.Encoding.UTF8.GetBytes(new string('[', 65) + "0" + new string(']', 65)),
            "encoding" => [0xff, 0xfe, 0x7b, 0],
            _ => null
        };
        if (content is not null) await File.WriteAllBytesAsync(bad, content);
        await vm.OpenDroppedFileAsync(bad);
        Assert.Same(original, vm.Document);
        Assert.Equal("{\"safe\":1}", vm.Document!.SourceText);
        Assert.Equal("{\"safe\":1}", await File.ReadAllTextAsync(good));
        if (content is not null) Assert.Equal(content, await File.ReadAllBytesAsync(bad));
        Assert.NotNull(dialogs.Error);
        Assert.DoesNotContain("secret", dialogs.Error!);
        var expected = failure switch { "malformed" => "malformed", "duplicate" => "Duplicate", "depth" => "nesting", "encoding" => "UTF-8", _ => "not be found" };
        Assert.Contains(expected, dialogs.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExternalModificationAndReadOnlySaveLeaveOriginalBytesAndEditsIntact()
    {
        var path = Path.Combine(directory, "file.json");
        await File.WriteAllTextAsync(path, "{\"x\":1}");
        var vm = new MainWindowViewModel(files, dialogs);
        await vm.OpenDroppedFileAsync(path);
        vm.SourceBuffer = "{\"x\":2}";
        await vm.SourceSynchronizationTask;
        await File.WriteAllTextAsync(path, "{\"x\":3}");
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Contains("outside", dialogs.Error!);
        Assert.Equal("{\"x\":3}", await File.ReadAllTextAsync(path));
        Assert.Equal("{\"x\":2}", vm.SourceBuffer);
        Assert.True(vm.Document!.IsModified);

        var readOnly = Path.Combine(directory, "readonly.json");
        await File.WriteAllTextAsync(readOnly, "{}");
        var readonlyVm = new MainWindowViewModel(files, dialogs);
        await readonlyVm.OpenDroppedFileAsync(readOnly);
        readonlyVm.SourceBuffer = "[1]";
        await readonlyVm.SourceSynchronizationTask;
        File.SetAttributes(readOnly, File.GetAttributes(readOnly) | FileAttributes.ReadOnly);
        try
        {
            await readonlyVm.SaveCommand.ExecuteAsync(null);
            Assert.Contains("read-only", dialogs.Error!);
            Assert.Equal("{}", await File.ReadAllTextAsync(readOnly));
            Assert.Equal("[1]", readonlyVm.SourceBuffer);
            Assert.True(readonlyVm.Document!.IsModified);
        }
        finally { File.SetAttributes(readOnly, FileAttributes.Normal); }
    }

    [Fact]
    public async Task CorruptSettingsAreReportedAndNotOverwritten()
    {
        var path = Path.Combine(directory, "settings.json");
        const string corrupt = "{\"secret\":broken";
        await File.WriteAllTextAsync(path, corrupt);
        var vm = new MainWindowViewModel(files, dialogs, settingsService: new JsonSettingsService(path));
        var settings = await vm.LoadSettingsAsync();
        Assert.Equal(JsonSettingsLoadIssue.Corrupted, settings.LoadIssue);
        Assert.Contains("left unchanged", dialogs.Error!);
        Assert.DoesNotContain("secret", dialogs.Error!);
        await vm.SaveSettingsAsync(1200, 800, 20, 20);
        Assert.Equal(corrupt, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task RemovedOriginalFileIsNotSilentlyRecreated()
    {
        var path = Path.Combine(directory, "removed.json");
        await File.WriteAllTextAsync(path, "{}");
        var vm = new MainWindowViewModel(files, dialogs);
        await vm.OpenDroppedFileAsync(path);
        vm.SourceBuffer = "[42]";
        await vm.SourceSynchronizationTask;
        File.Delete(path);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.False(File.Exists(path));
        Assert.Equal("[42]", vm.SourceBuffer);
        Assert.True(vm.Document!.IsModified);
        Assert.Contains("removed outside", dialogs.Error!);
    }

    [Fact]
    public async Task UnreadableSettingsAreReportedAndNotOverwritten()
    {
        var settings = new UnavailableSettings();
        var vm = new MainWindowViewModel(files, dialogs, settingsService: settings);
        var loaded = await vm.LoadSettingsAsync();
        Assert.Equal(JsonSettingsLoadIssue.Unavailable, loaded.LoadIssue);
        Assert.Contains("could not be read", dialogs.Error!);
        Assert.DoesNotContain("private", dialogs.Error!);
        await vm.SaveSettingsAsync(1200, 800, 20, 20);
        Assert.False(settings.SaveCalled);
    }

    [Fact]
    public void MessagesForAccessAndSaveFailuresNeverEchoExceptionDetails()
    {
        const string secret = "private JSON contents";
        var openDenied = UserErrorMessages.Open(new UnauthorizedAccessException(secret));
        var saveDenied = UserErrorMessages.Save(new SecurityException(secret));
        var failedSave = UserErrorMessages.Save(new IOException(secret));
        var exists = UserErrorMessages.Save(new JsonDestinationExistsException(new IOException(secret)));
        Assert.Contains("denied", openDenied);
        Assert.Contains("denied", saveDenied);
        Assert.Contains("could not be saved", failedSave);
        Assert.Contains("already exists", exists);
        foreach (var message in new[] { openDenied, saveDenied, failedSave, exists }) Assert.DoesNotContain(secret, message);
    }

    private sealed class FakeDialogs : IFileDialogs
    {
        public string? Error { get; private set; }
        public string? OpenFile() => null;
        public string? SaveFile(string? currentPath) => null;
        public UnsavedChoice ConfirmUnsavedChanges() => UnsavedChoice.Cancel;
        public void ShowError(string message) => Error = message;
    }

    private sealed class UnavailableSettings : ISettingsService
    {
        public bool SaveCalled { get; private set; }
        public Task<JsonEditorSettings> LoadAsync(CancellationToken cancellationToken = default) => throw new UnauthorizedAccessException("private JSON");
        public Task SaveAsync(JsonEditorSettings settings, CancellationToken cancellationToken = default) { SaveCalled = true; return Task.CompletedTask; }
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
