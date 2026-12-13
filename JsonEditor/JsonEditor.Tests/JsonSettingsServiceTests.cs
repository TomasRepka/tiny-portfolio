using System.Text.Json;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public sealed class JsonSettingsServiceTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "JsonEditorSettingsTests", Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(directory, "settings", "settings.json");
    public JsonSettingsServiceTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task MissingAndCorruptSettingsUseDefaults()
    {
        var service = new JsonSettingsService(SettingsPath);
        var missing = await service.LoadAsync();
        Assert.Equal(1100, missing.WindowWidth);
        Assert.Equal("Split", missing.ViewMode);
        Assert.Empty(missing.RecentFiles);
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        await File.WriteAllTextAsync(SettingsPath, "{broken");
        var corrupt = await service.LoadAsync();
        Assert.Equal(JsonSettingsLoadIssue.Corrupted, corrupt.LoadIssue);
        Assert.Equal(14, corrupt.FontSize);
        Assert.Equal(2, corrupt.IndentationSize);
    }

    [Fact]
    public async Task RoundTripPersistsPreferencesAndOnlyTenAvailableDistinctPaths()
    {
        var paths = new List<string>();
        for (var i = 0; i < 12; i++)
        {
            var path = Path.Combine(directory, $"{i}.json");
            await File.WriteAllTextAsync(path, "{\"privateDocumentContent\":true}");
            paths.Add(path);
        }
        var settings = new JsonEditorSettings
        {
            WindowWidth = 1280, WindowHeight = 840, WindowLeft = 100, WindowTop = 90,
            ViewMode = "Source", FontSize = 18, IndentationSize = 4, WordWrap = true,
            RecentFiles = [paths[0], paths[0], Path.Combine(directory, "missing.json"), .. paths.Skip(1)]
        };
        var service = new JsonSettingsService(SettingsPath);
        await service.SaveAsync(settings);
        var loaded = await service.LoadAsync();
        Assert.Equal(1280, loaded.WindowWidth);
        Assert.Equal(840, loaded.WindowHeight);
        Assert.Equal(100, loaded.WindowLeft);
        Assert.Equal(90, loaded.WindowTop);
        Assert.Equal("Source", loaded.ViewMode);
        Assert.Equal(18, loaded.FontSize);
        Assert.Equal(4, loaded.IndentationSize);
        Assert.True(loaded.WordWrap);
        Assert.Equal(paths.Take(10), loaded.RecentFiles);
        var saved = await File.ReadAllTextAsync(SettingsPath);
        Assert.DoesNotContain("privateDocumentContent", saved);
        using var json = JsonDocument.Parse(saved);
        Assert.Equal(JsonValueKind.Object, json.RootElement.ValueKind);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(SettingsPath)!, ".settings-*.tmp"));
    }

    [Fact]
    public async Task InvalidValuesAreReplacedAndMissingRecentFilesArePruned()
    {
        var existing = Path.Combine(directory, "exists.json");
        await File.WriteAllTextAsync(existing, "null");
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        var value = new JsonEditorSettings
        {
            WindowWidth = -1, WindowHeight = 0, ViewMode = "Other", FontSize = 1000, IndentationSize = -2,
            RecentFiles = [existing, Path.Combine(directory, "gone.json"), "relative.json"]
        };
        await File.WriteAllTextAsync(SettingsPath, JsonSerializer.Serialize(value));
        var loaded = await new JsonSettingsService(SettingsPath).LoadAsync();
        Assert.Equal(1100, loaded.WindowWidth);
        Assert.Equal(720, loaded.WindowHeight);
        Assert.Equal("Split", loaded.ViewMode);
        Assert.Equal(14, loaded.FontSize);
        Assert.Equal(2, loaded.IndentationSize);
        Assert.Equal(existing, Assert.Single(loaded.RecentFiles));
    }

    [Fact]
    public async Task CancelledSaveDoesNotChangeExistingSettings()
    {
        var service = new JsonSettingsService(SettingsPath);
        await service.SaveAsync(new JsonEditorSettings { ViewMode = "Tree" });
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SaveAsync(new JsonEditorSettings { ViewMode = "Source" }, cancellation.Token));
        Assert.Equal("Tree", (await service.LoadAsync()).ViewMode);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.LoadAsync(cancellation.Token));
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
