using System.Text.Json.Nodes;

namespace JsonEditor.Core;

/// <summary>Edits arrays transactionally and returns a fresh tree rooted at the document root.</summary>
public sealed class JsonArrayEditingService
{
    public JsonTreeNode AppendItem(JsonDocumentState document, JsonTreeNode arrayNode, JsonNode? value) =>
        Edit(document, arrayNode, array =>
        {
            JsonObjectEditingService.CheckValue(value);
            array.Add(value?.DeepClone());
        });

    /// <summary>Inserts at an index from zero through the array length, inclusive.</summary>
    public JsonTreeNode InsertItem(JsonDocumentState document, JsonTreeNode arrayNode, int index, JsonNode? value) =>
        Edit(document, arrayNode, array =>
        {
            if (index < 0 || index > array.Count) throw new ArgumentOutOfRangeException(nameof(index));
            JsonObjectEditingService.CheckValue(value);
            array.Insert(index, value?.DeepClone());
        });

    public JsonTreeNode DeleteItem(JsonDocumentState document, JsonTreeNode arrayNode, int index) =>
        Edit(document, arrayNode, array =>
        {
            RequireIndex(array, index);
            array.RemoveAt(index);
        });

    /// <summary>Inserts an independent copy immediately after the selected item.</summary>
    public JsonTreeNode DuplicateItem(JsonDocumentState document, JsonTreeNode arrayNode, int index) =>
        Edit(document, arrayNode, array =>
        {
            RequireIndex(array, index);
            array.Insert(index + 1, array[index]?.DeepClone());
        });

    public JsonTreeNode MoveItemUp(JsonDocumentState document, JsonTreeNode arrayNode, int index) =>
        Edit(document, arrayNode, array =>
        {
            RequireIndex(array, index);
            if (index == 0) throw new ArgumentOutOfRangeException(nameof(index), "The first item cannot move up.");
            Move(array, index, index - 1);
        });

    public JsonTreeNode MoveItemDown(JsonDocumentState document, JsonTreeNode arrayNode, int index) =>
        Edit(document, arrayNode, array =>
        {
            RequireIndex(array, index);
            if (index == array.Count - 1) throw new ArgumentOutOfRangeException(nameof(index), "The last item cannot move down.");
            Move(array, index, index + 1);
        });

    private static void Move(JsonArray array, int from, int to)
    {
        var value = array[from];
        array.RemoveAt(from);
        array.Insert(to, value);
    }

    private static void RequireIndex(JsonArray array, int index)
    {
        if (index < 0 || index >= array.Count) throw new ArgumentOutOfRangeException(nameof(index));
    }

    private static JsonTreeNode Edit(JsonDocumentState document, JsonTreeNode arrayNode, Action<JsonArray> change)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(arrayNode);
        if (!document.HasDocument || document.Validation.Status != JsonValidationStatus.Valid)
            throw new InvalidOperationException("A valid loaded document is required for structured editing.");

        var chain = new Stack<JsonTreeNode>();
        var treeRoot = arrayNode;
        while (treeRoot.Parent is not null) { chain.Push(treeRoot); treeRoot = treeRoot.Parent; }
        if (!ReferenceEquals(treeRoot.Value, document.Root))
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
        if (target is not JsonArray array) throw new ArgumentException("The selected node must be an array.", nameof(arrayNode));
        change(array);
        var source = root!.ToJsonString();
        var validation = new JsonValidationService().Validate(source);
        if (validation.Status != JsonValidationStatus.Valid)
            throw new ArgumentException(validation.ErrorMessage ?? "The edit produced invalid JSON.");
        document.SetValidDocument(root, source, isModified: true);
        return new JsonTreeService().BuildTree(document.Root);
    }

    private static JsonNode? GetChild(JsonNode? parent, JsonTreeNode node)
    {
        if (parent is JsonObject obj && node.Name is not null && obj.TryGetPropertyValue(node.Name, out var value)) return value;
        if (parent is JsonArray array && node.ArrayIndex is int index && index >= 0 && index < array.Count) return array[index];
        throw new InvalidOperationException("The selected tree node is stale.");
    }
}
