namespace JsonEditor.Core;

public interface IJsonSearchService
{
    /// <summary>Searches the tree in document order without modifying the JSON model.</summary>
    IReadOnlyList<JsonSearchResult> Search(JsonTreeNode root, string query, JsonSearchOptions? options = null, CancellationToken cancellationToken = default);
}
