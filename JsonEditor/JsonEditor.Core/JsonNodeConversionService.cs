using System.Text.Json;
using System.Text.Json.Nodes;

namespace JsonEditor.Core;

/// <summary>Prepares and applies explicit node type conversions without presenting confirmation UI.</summary>
public sealed class JsonNodeConversionService
{
    /// <summary>
    /// Converts scalars to strings using JSON text, or parses a string as a JSON number or boolean.
    /// Any value can become null, an empty object, or an empty array; containers can become strings
    /// containing their JSON text. Same-type conversions retain the value.
    /// </summary>
    public JsonConversionPlan Prepare(JsonDocumentState document, JsonTreeNode node, JsonNodeType targetType)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(node);
        if (!document.HasDocument || document.Validation.Status != JsonValidationStatus.Valid)
            throw new InvalidOperationException("A valid loaded document is required for conversion.");
        if (!Enum.IsDefined(targetType)) throw new ArgumentOutOfRangeException(nameof(targetType));

        var chain = new Stack<JsonTreeNode>();
        var treeRoot = node;
        while (treeRoot.Parent is not null) { chain.Push(treeRoot); treeRoot = treeRoot.Parent; }
        if (!ReferenceEquals(treeRoot.Value, document.Root))
            throw new InvalidOperationException("The selected tree does not match the current document.");
        JsonNode? original = document.Root;
        foreach (var segment in chain)
        {
            original = GetChild(original, segment);
            if (!ReferenceEquals(original, segment.Value)) throw new InvalidOperationException("The selected tree node is stale.");
        }

        var currentType = GetNodeType(original);
        var requiresConfirmation = currentType != targetType &&
            (original is JsonObject { Count: > 0 } || original is JsonArray { Count: > 0 });
        JsonObjectEditingService.CheckValue(document.Root);
        var replacement = ConvertValue(original, currentType, targetType);
        var root = document.Root?.DeepClone();
        if (chain.Count == 0) root = replacement;
        else
        {
            var segments = chain.ToArray();
            JsonNode? parent = root;
            for (var i = 0; i < segments.Length - 1; i++) parent = GetChild(parent, segments[i]);
            var last = segments[^1];
            if (parent is JsonObject obj && last.Name is not null) obj[last.Name] = replacement;
            else if (parent is JsonArray array && last.ArrayIndex is int index && index >= 0 && index < array.Count) array[index] = replacement;
            else throw new InvalidOperationException("The selected tree node is stale.");
        }
        var result = root?.ToJsonString() ?? "null";
        var validation = new JsonValidationService().Validate(result);
        if (validation.Status != JsonValidationStatus.Valid)
            throw new ArgumentException(validation.ErrorMessage ?? "Conversion produced invalid JSON.");
        return new JsonConversionPlan(document, document.Root, document.SourceText, document.Root?.ToJsonString() ?? "null", result, targetType, requiresConfirmation);
    }

    /// <summary>Applies a prepared conversion after the caller has confirmed any destructive change.</summary>
    public JsonTreeNode Apply(JsonConversionPlan plan, bool confirmed = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.RequiresConfirmation && !confirmed)
            throw new InvalidOperationException("This conversion requires explicit confirmation.");
        var document = plan.Document;
        if (plan.Applied || !document.HasDocument || document.Validation.Status != JsonValidationStatus.Valid ||
            !ReferenceEquals(document.Root, plan.OriginalRoot) || document.SourceText != plan.OriginalSource ||
            (document.Root?.ToJsonString() ?? "null") != plan.OriginalModel)
            throw new InvalidOperationException("The conversion plan is stale.");
        var root = JsonNode.Parse(plan.ResultSource, documentOptions: new JsonDocumentOptions { MaxDepth = JsonValidationService.MaximumNestingDepth });
        document.SetValidDocument(root, plan.ResultSource, isModified: true);
        plan.Applied = true;
        return new JsonTreeService().BuildTree(root);
    }

    private static JsonNode? ConvertValue(JsonNode? value, JsonNodeType source, JsonNodeType target)
    {
        if (source == target) return value?.DeepClone();
        switch (target)
        {
            case JsonNodeType.String:
                return JsonValue.Create(value?.ToJsonString() ?? "null");
            case JsonNodeType.Number:
                if (source == JsonNodeType.String)
                {
                    var text = value!.GetValue<string>();
                    try
                    {
                        var number = JsonNode.Parse(text);
                        if (number?.GetValueKind() == JsonValueKind.Number) return number;
                    }
                    catch (JsonException) { }
                }
                throw new ArgumentException("The value cannot be converted to a JSON number.");
            case JsonNodeType.Boolean:
                if (source == JsonNodeType.String)
                {
                    var text = value!.GetValue<string>();
                    if (text == "true") return JsonValue.Create(true);
                    if (text == "false") return JsonValue.Create(false);
                }
                throw new ArgumentException("The value cannot be converted to a JSON boolean.");
            case JsonNodeType.Null: return null;
            case JsonNodeType.Object: return new JsonObject();
            case JsonNodeType.Array: return new JsonArray();
            default: throw new ArgumentOutOfRangeException(nameof(target));
        }
    }

    private static JsonNodeType GetNodeType(JsonNode? node) => (node?.GetValueKind() ?? JsonValueKind.Null) switch
    {
        JsonValueKind.String => JsonNodeType.String,
        JsonValueKind.Number => JsonNodeType.Number,
        JsonValueKind.True or JsonValueKind.False => JsonNodeType.Boolean,
        JsonValueKind.Null => JsonNodeType.Null,
        JsonValueKind.Object => JsonNodeType.Object,
        JsonValueKind.Array => JsonNodeType.Array,
        _ => throw new ArgumentException("Unsupported JSON value.")
    };

    private static JsonNode? GetChild(JsonNode? parent, JsonTreeNode node)
    {
        if (parent is JsonObject obj && node.Name is not null && obj.TryGetPropertyValue(node.Name, out var value)) return value;
        if (parent is JsonArray array && node.ArrayIndex is int index && index >= 0 && index < array.Count) return array[index];
        throw new InvalidOperationException("The selected tree node is stale.");
    }
}
