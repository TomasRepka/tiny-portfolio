namespace JsonEditor.Core;

/// <summary>Loads and saves validated JSON documents.</summary>
public interface IJsonFileService
{
    Task<JsonDocumentState> LoadAsync(string path, CancellationToken cancellationToken = default);
    Task SaveAsync(JsonDocumentState document, CancellationToken cancellationToken = default);
    /// <summary>Saves to a new path. Existing unrelated files are not overwritten.</summary>
    Task SaveAsAsync(JsonDocumentState document, string path, CancellationToken cancellationToken = default);
}
