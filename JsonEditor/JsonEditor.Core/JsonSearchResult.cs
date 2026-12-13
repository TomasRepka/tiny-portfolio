namespace JsonEditor.Core;

/// <summary>One matching node. MatchedText is the first matching field's full text.</summary>
public sealed record JsonSearchResult(JsonTreeNode Node, string MatchedText, JsonSearchFields MatchedFields)
{
    public string Path => Node.Path;
    public string JsonPointer => Node.JsonPointer;
    public string DisplayValue => Node.DisplayValue;
}
