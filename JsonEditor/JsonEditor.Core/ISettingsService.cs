namespace JsonEditor.Core;

/// <summary>Loads and saves local application preferences.</summary>
public interface ISettingsService
{
    Task<JsonEditorSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(JsonEditorSettings settings, CancellationToken cancellationToken = default);
}
