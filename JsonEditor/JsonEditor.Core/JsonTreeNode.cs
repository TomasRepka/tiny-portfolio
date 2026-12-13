using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace JsonEditor.Core;

/// <summary>A JSON value and its location. Children are created on first access and then cached.</summary>
public sealed class JsonTreeNode
{
    private readonly Lazy<IReadOnlyList<JsonTreeNode>> children;

    internal JsonTreeNode(JsonNode? value, JsonTreeNode? parent, string? name, int? arrayIndex, string path, string jsonPointer)
    {
        Value = value;
        Parent = parent;
        Name = name;
        ArrayIndex = arrayIndex;
        Path = path;
        JsonPointer = jsonPointer;
        children = new Lazy<IReadOnlyList<JsonTreeNode>>(CreateChildren);
    }

    /// <summary>Object property name, or null for an array item or the root.</summary>
    public string? Name { get; }
    /// <summary>Zero-based array index, or null for an object property or the root.</summary>
    public int? ArrayIndex { get; }
    public JsonNode? Value { get; }
    public JsonTreeNode? Parent { get; }
    /// <summary>A JSONPath using bracket notation and JSON-escaped property names.</summary>
    public string Path { get; }
    /// <summary>An RFC 6901 JSON Pointer; the root pointer is empty.</summary>
    public string JsonPointer { get; }
    public JsonValueKind DataType => Value?.GetValueKind() ?? JsonValueKind.Null;
    public string DisplayValue => DataType switch
    {
        JsonValueKind.Object => "{…}",
        JsonValueKind.Array => "[…]",
        JsonValueKind.String => Value!.GetValue<string>(),
        JsonValueKind.Null => "null",
        _ => Value!.ToJsonString()
    };
    public IReadOnlyList<JsonTreeNode> Children => children.Value;

    private IReadOnlyList<JsonTreeNode> CreateChildren()
    {
        if (Value is JsonArray array) return new LazyChildren(array.Count, index => ArrayChild(array, index));
        if (Value is JsonObject obj)
        {
            var properties = obj.ToArray();
            return new LazyChildren(properties.Length, index => ObjectChild(properties[index]));
        }
        return Array.Empty<JsonTreeNode>();
    }

    // Search walks without populating the UI cache or retaining every visited node.
    internal IEnumerable<JsonTreeNode> EnumerateChildrenUncached()
    {
        if (Value is JsonObject obj)
            foreach (var property in obj) yield return ObjectChild(property);
        else if (Value is JsonArray array)
            for (var index = 0; index < array.Count; index++) yield return ArrayChild(array, index);
    }

    private JsonTreeNode ObjectChild(KeyValuePair<string, JsonNode?> property)
    {
        var name = property.Key;
        var pointerToken = name.Replace("~", "~0").Replace("/", "~1");
        return new JsonTreeNode(property.Value, this, name, null,
            Path + "[" + JsonSerializer.Serialize(name) + "]", JsonPointer + "/" + pointerToken);
    }

    private JsonTreeNode ArrayChild(JsonArray array, int index)
    {
        var indexText = index.ToString(CultureInfo.InvariantCulture);
        return new JsonTreeNode(array[index], this, null, index, Path + "[" + indexText + "]", JsonPointer + "/" + indexText);
    }

    private sealed class LazyChildren(int count, Func<int, JsonTreeNode> create) : IReadOnlyList<JsonTreeNode>
    {
        private readonly JsonTreeNode?[] cache = new JsonTreeNode?[count];
        public int Count => cache.Length;
        public JsonTreeNode this[int index]
        {
            get { lock (cache) return cache[index] ??= create(index); }
        }
        public IEnumerator<JsonTreeNode> GetEnumerator()
        {
            for (var i = 0; i < Count; i++) yield return this[i];
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
