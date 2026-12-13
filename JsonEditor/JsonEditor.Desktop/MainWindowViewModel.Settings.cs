using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JsonEditor.Core;

namespace JsonEditor.Desktop;

public partial class MainWindowViewModel
{
    [ObservableProperty] private double editorFontSize = 14;
    [ObservableProperty] private int indentationSize = 2;
    public IReadOnlyList<double> FontSizes { get; } = Enumerable.Range(8, 29).Select(value => (double)value).ToArray();
    public IReadOnlyList<int> IndentationSizes { get; } = Enumerable.Range(1, 8).ToArray();
    public ObservableCollection<string> RecentFiles { get; } = new();
    private bool preserveExistingSettings;

    public async Task<JsonEditorSettings> LoadSettingsAsync()
    {
        JsonEditorSettings settings;
        try { settings = settingsService is null ? new() : await settingsService.LoadAsync(); }
        catch (Exception) { settings = new() { LoadIssue = JsonSettingsLoadIssue.Unavailable }; }
        preserveExistingSettings = settings.LoadIssue != JsonSettingsLoadIssue.None;
        if (settings.LoadIssue == JsonSettingsLoadIssue.Corrupted)
            dialogs.ShowError("Settings are invalid. Defaults will be used, and the settings file will be left unchanged.");
        else if (settings.LoadIssue == JsonSettingsLoadIssue.Unavailable)
            dialogs.ShowError("Settings could not be read. Defaults will be used, and the settings file will be left unchanged.");
        EditorFontSize = settings.FontSize;
        IndentationSize = settings.IndentationSize;
        WordWrap = settings.WordWrap;
        if (Enum.TryParse<EditorViewMode>(settings.ViewMode, out var mode) && Enum.IsDefined(mode)) ViewMode = mode;
        RecentFiles.Clear();
        foreach (var path in settings.RecentFiles.Take(10)) RecentFiles.Add(path);
        return settings;
    }

    public async Task SaveSettingsAsync(double width, double height, double left, double top)
    {
        if (settingsService is null || preserveExistingSettings) return;
        var settings = new JsonEditorSettings
        {
            WindowWidth = width, WindowHeight = height, WindowLeft = left, WindowTop = top,
            ViewMode = ViewMode.ToString(), FontSize = EditorFontSize, IndentationSize = IndentationSize,
            WordWrap = WordWrap, RecentFiles = RecentFiles.ToList()
        };
        try { await settingsService.SaveAsync(settings); }
        catch (Exception) { dialogs.ShowError("Application settings could not be saved. Check access to the settings folder."); }
    }

    private void AddRecentFile(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var existing = RecentFiles.FirstOrDefault(item => string.Equals(item, fullPath, comparison));
        if (existing is not null) RecentFiles.Remove(existing);
        RecentFiles.Insert(0, fullPath);
        while (RecentFiles.Count > 10) RecentFiles.RemoveAt(RecentFiles.Count - 1);
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task OpenRecentAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        SetBusy(true);
        try { await OpenPathCoreAsync(path); }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            RecentFiles.Remove(path);
            dialogs.ShowError("The recent file is no longer available.");
        }
        catch (Exception exception) { dialogs.ShowError(UserErrorMessages.Open(exception)); }
        finally { SetBusy(false); }
    }
}
