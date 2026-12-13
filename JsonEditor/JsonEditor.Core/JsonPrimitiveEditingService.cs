using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JsonEditor.Core;

/// <summary>Edits primitive values and synchronizes the document's JSON source.</summary>
public sealed class JsonPrimitiveEditingService
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>
    /// Replaces a primitive node. String input is unquoted text; number input is a JSON number;
    /// boolean input is "true" or "false"; null input is "null". Rebuild the tree after an edit.
    /// </summary>
    public void Edit(JsonDocumentState document, JsonTreeNode node, JsonPrimitiveType type, string input)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(input);
        if (!document.HasDocument || document.Validation.Status != JsonValidationStatus.Valid)
            throw new InvalidOperationException("A valid loaded document is required for structured editing.");

        var chain = new Stack<JsonTreeNode>();
        for (var current = node; current.Parent is not null; current = current.Parent)
            chain.Push(current);
        var rootNode = node;
        while (rootNode.Parent is not null) rootNode = rootNode.Parent;
        if (!ReferenceEquals(rootNode.Value, document.Root))
            throw new InvalidOperationException("The selected tree does not match the current document.");

        JsonNode? original = document.Root;
        foreach (var segment in chain)
        {
            original = GetChild(original, segment);
            if (!ReferenceEquals(original, segment.Value))
                throw new InvalidOperationException("The selected tree node is stale.");
        }
        if (original is JsonObject or JsonArray)
            throw new ArgumentException("Only primitive values can be edited.", nameof(node));

        var replacement = CreateValue(type, input);
        var root = document.Root?.DeepClone();
        if (chain.Count == 0)
        {
            root = replacement;
        }
        else
        {
            JsonNode? parent = root;
            var segments = chain.ToArray();
            for (var i = 0; i < segments.Length - 1; i++) parent = GetChild(parent, segments[i]);
            var last = segments[^1];
            if (parent is JsonObject obj && last.Name is not null) obj[last.Name] = replacement;
            else if (parent is JsonArray array && last.ArrayIndex is int index && index < array.Count) array[index] = replacement;
            else throw new InvalidOperationException("The selected tree node is stale.");
        }

        var source = root?.ToJsonString() ?? "null";
        document.SetValidDocument(root, source, isModified: true);
    }

    private static JsonNode? GetChild(JsonNode? parent, JsonTreeNode segment)
    {
        if (parent is JsonObject obj && segment.Name is not null && obj.TryGetPropertyValue(segment.Name, out var value))
            return value;
        if (parent is JsonArray array && segment.ArrayIndex is int index && index >= 0 && index < array.Count)
            return array[index];
        throw new InvalidOperationException("The selected tree node is stale.");
    }

    private static JsonNode? CreateValue(JsonPrimitiveType type, string input)
    {
        switch (type)
        {
            case JsonPrimitiveType.String:
                try { _ = StrictUtf8.GetByteCount(input); }
                catch (EncoderFallbackException exception) { throw new ArgumentException("String contains invalid Unicode.", nameof(input), exception); }
                return JsonValue.Create(input);
            case JsonPrimitiveType.Number:
                try
                {
                    var number = JsonNode.Parse(input);
                    if (number?.GetValueKind() == JsonValueKind.Number) return number;
                }
                catch (JsonException exception) { throw new ArgumentException("Value must be a JSON number.", nameof(input), exception); }
                throw new ArgumentException("Value must be a JSON number.", nameof(input));
            case JsonPrimitiveType.Boolean:
                if (input == "true") return JsonValue.Create(true);
                if (input == "false") return JsonValue.Create(false);
                throw new ArgumentException("Value must be true or false.", nameof(input));
            case JsonPrimitiveType.Null:
                if (input == "null") return null;
                throw new ArgumentException("Value must be null.", nameof(input));
            default:
                throw new ArgumentOutOfRangeException(nameof(type));
        }
    }
}
