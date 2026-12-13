namespace JsonEditor.Core;

public enum JsonSettingsLoadIssue { None, Corrupted, Unavailable }

/// <summary>Application preferences only; never contains document contents.</summary>
public sealed class JsonEditorSettings
{
    public double WindowWidth { get; set; } = 1100;
    public double WindowHeight { get; set; } = 720;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public string ViewMode { get; set; } = "Split";
    public double FontSize { get; set; } = 14;
    public int IndentationSize { get; set; } = 2;
    public bool WordWrap { get; set; }
    public List<string> RecentFiles { get; set; } = new();
    [System.Text.Json.Serialization.JsonIgnore]
    public JsonSettingsLoadIssue LoadIssue { get; set; }
}
