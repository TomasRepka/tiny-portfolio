using System.Text.Json.Nodes;

namespace JsonEditor.Core;

/// <summary>Coordinates source text, the mutable model, and document state.</summary>
public interface IJsonDocumentService
{
    JsonDocumentState CreateDocument(string sourceText, string? originalFilePath = null);
    void UpdateSource(JsonDocumentState document, string sourceText);

    /// <summary>Updates the document from a JSON root; null represents a valid JSON null.</summary>
    void UpdateRoot(JsonDocumentState document, JsonNode? root);

    string Format(string sourceText, int indentationSize = 2);
    string Minify(string sourceText);
}
