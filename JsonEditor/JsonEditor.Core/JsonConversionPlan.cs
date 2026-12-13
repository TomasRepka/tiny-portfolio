using System.Text.Json.Nodes;

namespace JsonEditor.Core;

/// <summary>A prepared conversion tied to the document state at preparation time.</summary>
public sealed class JsonConversionPlan
{
    internal JsonConversionPlan(JsonDocumentState document, JsonNode? root, string source, string model, string result, JsonNodeType targetType, bool requiresConfirmation)
    {
        Document = document;
        OriginalRoot = root;
        OriginalSource = source;
        OriginalModel = model;
        ResultSource = result;
        TargetType = targetType;
        RequiresConfirmation = requiresConfirmation;
    }

    public JsonNodeType TargetType { get; }
    public bool RequiresConfirmation { get; }
    internal JsonDocumentState Document { get; }
    internal JsonNode? OriginalRoot { get; }
    internal string OriginalSource { get; }
    internal string OriginalModel { get; }
    internal string ResultSource { get; }
    internal bool Applied { get; set; }
}
