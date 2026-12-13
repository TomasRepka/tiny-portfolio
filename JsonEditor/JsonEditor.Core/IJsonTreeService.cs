using System.Text.Json.Nodes;

namespace JsonEditor.Core;

public interface IJsonTreeService
{
    /// <summary>Builds a tree for the supplied root; null represents a JSON null value. Rebuild after structural model changes because expanded children are cached.</summary>
    JsonTreeNode BuildTree(JsonNode? root);
}
