using System.Text.Json;

namespace JsonEditor.Core;

/// <summary>Persists preferences as JSON in the user's local application data directory.</summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string path;

    public JsonSettingsService(string? path = null) => this.path = path ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JsonEditor", "settings.json");

    public async Task<JsonEditorSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            var settings = await JsonSerializer.DeserializeAsync<JsonEditorSettings>(stream, Options, cancellationToken).ConfigureAwait(false);
            return settings is null ? new JsonEditorSettings { LoadIssue = JsonSettingsLoadIssue.Corrupted } : Normalize(settings, removeUnavailable: true);
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        catch (JsonException) { return new() { LoadIssue = JsonSettingsLoadIssue.Corrupted }; }
        catch (IOException) { return new() { LoadIssue = JsonSettingsLoadIssue.Unavailable }; }
        catch (UnauthorizedAccessException) { return new() { LoadIssue = JsonSettingsLoadIssue.Unavailable }; }
        catch (System.Security.SecurityException) { return new() { LoadIssue = JsonSettingsLoadIssue.Unavailable }; }
    }

    public async Task SaveAsync(JsonEditorSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = Normalize(settings, removeUnavailable: true);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".settings-{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                created = true;
                await JsonSerializer.SerializeAsync(stream, normalized, Options, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
            created = false;
        }
        finally
        {
            if (created) { try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }

    private static JsonEditorSettings Normalize(JsonEditorSettings settings, bool removeUnavailable)
    {
        var defaults = new JsonEditorSettings();
        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var paths = new List<string>();
        foreach (var value in settings.RecentFiles ?? new List<string>())
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            try
            {
                if (!Path.IsPathFullyQualified(value)) continue;
                var fullPath = Path.GetFullPath(value);
                if ((!removeUnavailable || File.Exists(fullPath)) && seen.Add(fullPath)) paths.Add(fullPath);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { }
            if (paths.Count == 10) break;
        }
        return new JsonEditorSettings
        {
            WindowWidth = double.IsFinite(settings.WindowWidth) && settings.WindowWidth is >= 660 and <= 10000 ? settings.WindowWidth : defaults.WindowWidth,
            WindowHeight = double.IsFinite(settings.WindowHeight) && settings.WindowHeight is >= 420 and <= 10000 ? settings.WindowHeight : defaults.WindowHeight,
            WindowLeft = settings.WindowLeft is double left && double.IsFinite(left) ? left : null,
            WindowTop = settings.WindowTop is double top && double.IsFinite(top) ? top : null,
            ViewMode = settings.ViewMode is "Tree" or "Source" or "Split" ? settings.ViewMode : defaults.ViewMode,
            FontSize = double.IsFinite(settings.FontSize) && settings.FontSize is >= 8 and <= 36 ? Math.Round(settings.FontSize) : defaults.FontSize,
            IndentationSize = settings.IndentationSize is >= 1 and <= 8 ? settings.IndentationSize : defaults.IndentationSize,
            WordWrap = settings.WordWrap,
            RecentFiles = paths
        };
    }
}
