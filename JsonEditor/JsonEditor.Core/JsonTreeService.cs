using System.Text.Json.Nodes;

namespace JsonEditor.Core;

/// <summary>Creates a lazily expanded tree over a mutable JSON model.</summary>
public sealed class JsonTreeService : IJsonTreeService
{
    public JsonTreeNode BuildTree(JsonNode? root) => new(root, null, null, null, "$", "");
}
