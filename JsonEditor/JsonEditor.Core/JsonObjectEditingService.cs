using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JsonEditor.Core;

/// <summary>Edits object properties transactionally. Rebuild the tree after each successful edit.</summary>
public sealed class JsonObjectEditingService
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public void AddProperty(JsonDocumentState document, JsonTreeNode objectNode, string name, JsonNode? value)
    {
        CheckName(name);
        Edit(document, objectNode, obj =>
        {
            if (obj.ContainsKey(name)) throw new ArgumentException("A property with that name already exists.", nameof(name));
            CheckValue(value);
            obj.Add(name, value?.DeepClone());
        });
    }

    public void RenameProperty(JsonDocumentState document, JsonTreeNode objectNode, string name, string newName)
    {
        CheckName(name);
        CheckName(newName);
        Edit(document, objectNode, obj =>
        {
            var index = RequireProperty(obj, name);
            if (name == newName) return;
            if (obj.ContainsKey(newName)) throw new ArgumentException("A property with that name already exists.", nameof(newName));
            var value = obj[name];
            obj.RemoveAt(index);
            obj.Insert(index, newName, value);
        });
    }

    public void DeleteProperty(JsonDocumentState document, JsonTreeNode objectNode, string name)
    {
        CheckName(name);
        Edit(document, objectNode, obj => obj.RemoveAt(RequireProperty(obj, name)));
    }

    /// <summary>Duplicates a property immediately after the original, returning the generated unique name.</summary>
    public string DuplicateProperty(JsonDocumentState document, JsonTreeNode objectNode, string name)
    {
        CheckName(name);
        string? generated = null;
        Edit(document, objectNode, obj =>
        {
            var index = RequireProperty(obj, name);
            var baseName = name + " copy";
            generated = baseName;
            for (var suffix = 2; obj.ContainsKey(generated); suffix++) generated = $"{baseName} {suffix}";
            obj.Insert(index + 1, generated, obj[name]?.DeepClone());
        });
        return generated!;
    }

    public void ReplacePropertyValue(JsonDocumentState document, JsonTreeNode objectNode, string name, JsonNode? value)
    {
        CheckName(name);
        Edit(document, objectNode, obj =>
        {
            _ = RequireProperty(obj, name);
            CheckValue(value);
            obj[name] = value?.DeepClone();
        });
    }

    private static void Edit(JsonDocumentState document, JsonTreeNode objectNode, Action<JsonObject> change)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(objectNode);
        if (!document.HasDocument || document.Validation.Status != JsonValidationStatus.Valid)
            throw new InvalidOperationException("A valid loaded document is required for structured editing.");
        var chain = new Stack<JsonTreeNode>();
        var rootNode = objectNode;
        while (rootNode.Parent is not null) { chain.Push(rootNode); rootNode = rootNode.Parent; }
        if (!ReferenceEquals(rootNode.Value, document.Root))
            throw new InvalidOperationException("The selected tree does not match the current document.");

        var root = document.Root?.DeepClone();
        JsonNode? original = document.Root;
        JsonNode? target = root;
        foreach (var segment in chain)
        {
            original = GetChild(original, segment);
            if (!ReferenceEquals(original, segment.Value)) throw new InvalidOperationException("The selected tree node is stale.");
            target = GetChild(target, segment);
        }
        if (target is not JsonObject obj) throw new ArgumentException("The selected node must be an object.", nameof(objectNode));
        change(obj);
        var source = root!.ToJsonString();
        var validation = new JsonValidationService().Validate(source);
        if (validation.Status != JsonValidationStatus.Valid)
            throw new ArgumentException(validation.ErrorMessage ?? "The edit produced invalid JSON.");
        document.SetValidDocument(root, source, isModified: true);
    }

    private static JsonNode? GetChild(JsonNode? parent, JsonTreeNode node)
    {
        if (parent is JsonObject obj && node.Name is not null && obj.TryGetPropertyValue(node.Name, out var value)) return value;
        if (parent is JsonArray array && node.ArrayIndex is int index && index >= 0 && index < array.Count) return array[index];
        throw new InvalidOperationException("The selected tree node is stale.");
    }

    private static int RequireProperty(JsonObject obj, string name)
    {
        var index = obj.IndexOf(name);
        if (index < 0) throw new ArgumentException("The property does not exist.", nameof(name));
        return index;
    }

    private static void CheckName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        try { _ = StrictUtf8.GetByteCount(name); }
        catch (EncoderFallbackException exception) { throw new ArgumentException("Property name contains invalid Unicode.", nameof(name), exception); }
    }

    internal static void CheckValue(JsonNode? value)
    {
        if (value is JsonObject obj)
        {
            foreach (var property in obj) { CheckName(property.Key); CheckValue(property.Value); }
        }
        else if (value is JsonArray array)
        {
            foreach (var item in array) CheckValue(item);
        }
        else if (value?.GetValueKind() == JsonValueKind.String)
        {
            CheckName(value.GetValue<string>());
        }
    }
}
