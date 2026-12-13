using System.Text.Json;
using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonPrimitiveEditingServiceTests
{
    private readonly JsonPrimitiveEditingService editor = new();
    private readonly JsonTreeService trees = new();

    [Theory]
    [InlineData(JsonPrimitiveType.String, "hello \"雪\"", JsonValueKind.String, "hello \"雪\"")]
    [InlineData(JsonPrimitiveType.Number, "123456789012345678901234567890.123456789012345678901", JsonValueKind.Number, "123456789012345678901234567890.123456789012345678901")]
    [InlineData(JsonPrimitiveType.Boolean, "true", JsonValueKind.True, "true")]
    [InlineData(JsonPrimitiveType.Boolean, "false", JsonValueKind.False, "false")]
    [InlineData(JsonPrimitiveType.Null, "null", JsonValueKind.Null, "null")]
    public void EditsObjectValuesAndPreservesUnrelatedNodes(JsonPrimitiveType type, string input, JsonValueKind kind, string expected)
    {
        const string original = "{\"target\":1,\"other\":{\"n\":123456789012345678901234567890,\"s\":\"雪\"}}";
        var state = State(original);
        var target = trees.BuildTree(state.Root).Children[0];
        editor.Edit(state, target, type, input);

        Assert.True(state.IsModified);
        Assert.Equal(JsonValidationStatus.Valid, state.Validation.Status);
        Assert.True(state.HasLastValidDocument);
        using var result = JsonDocument.Parse(state.SourceText);
        var edited = result.RootElement.GetProperty("target");
        Assert.Equal(kind, edited.ValueKind);
        Assert.Equal(expected, kind == JsonValueKind.String ? edited.GetString() : edited.GetRawText());
        Assert.Equal("123456789012345678901234567890", result.RootElement.GetProperty("other").GetProperty("n").GetRawText());
        Assert.Equal("雪", state.Root!["other"]!["s"]!.GetValue<string>());
        Assert.Equal(JsonValueKind.Number, state.LastValidDocument!["other"]!["n"]!.GetValueKind());
    }

    [Fact]
    public void EditsArrayElementWithoutChangingNeighbors()
    {
        var state = State("[\"a\",null,3]");
        editor.Edit(state, trees.BuildTree(state.Root).Children[1], JsonPrimitiveType.Number, "-0.12345678901234567890123456789e+500");
        Assert.Equal("[\"a\",-0.12345678901234567890123456789e+500,3]", state.SourceText);
    }

    [Fact]
    public void ReplacesNullRootAndCanSetRootBackToNull()
    {
        var state = State("null");
        editor.Edit(state, trees.BuildTree(state.Root), JsonPrimitiveType.String, "text");
        Assert.Equal("\"text\"", state.SourceText);
        editor.Edit(state, trees.BuildTree(state.Root), JsonPrimitiveType.Null, "null");
        Assert.True(state.HasDocument);
        Assert.Null(state.Root);
        Assert.Equal("null", state.SourceText);
    }

    [Theory]
    [InlineData(JsonPrimitiveType.Number, "\"123\"")]
    [InlineData(JsonPrimitiveType.Number, "01")]
    [InlineData(JsonPrimitiveType.Number, "NaN")]
    [InlineData(JsonPrimitiveType.Boolean, "True")]
    [InlineData(JsonPrimitiveType.Boolean, "1")]
    [InlineData(JsonPrimitiveType.Null, "")]
    public void RejectsValuesOfWrongTypeWithoutChangingDocument(JsonPrimitiveType type, string input)
    {
        var state = State("[1,2]");
        var root = state.Root;
        Assert.Throws<ArgumentException>(() => editor.Edit(state, trees.BuildTree(root).Children[0], type, input));
        Assert.Same(root, state.Root);
        Assert.Equal("[1,2]", state.SourceText);
        Assert.False(state.IsModified);
    }

    [Fact]
    public void RejectsUnpairedSurrogateInString()
    {
        var state = State("null");
        var invalid = new string((char)0xD800, 1);
        Assert.Throws<ArgumentException>(() => editor.Edit(state, trees.BuildTree(state.Root), JsonPrimitiveType.String, invalid));
        Assert.Equal("null", state.SourceText);
        Assert.False(state.IsModified);
    }

    [Fact]
    public void RejectsObjectsAndStaleNodes()
    {
        var state = State("{\"a\":{\"b\":1}}");
        var tree = trees.BuildTree(state.Root);
        Assert.Throws<ArgumentException>(() => editor.Edit(state, tree.Children[0], JsonPrimitiveType.Null, "null"));
        editor.Edit(state, tree.Children[0].Children[0], JsonPrimitiveType.Number, "2");
        Assert.Throws<InvalidOperationException>(() => editor.Edit(state, tree.Children[0].Children[0], JsonPrimitiveType.Number, "3"));
        Assert.Equal("{\"a\":{\"b\":2}}", state.SourceText);
    }

    [Fact]
    public void RejectsInvalidOrUnloadedDocument()
    {
        var state = new JsonDocumentState();
        Assert.Throws<InvalidOperationException>(() => editor.Edit(state, trees.BuildTree(null), JsonPrimitiveType.Null, "null"));
        state = State("1");
        var tree = trees.BuildTree(state.Root);
        state.SetInvalidSource("[", new(JsonValidationStatus.Invalid));
        Assert.Throws<InvalidOperationException>(() => editor.Edit(state, tree, JsonPrimitiveType.Null, "null"));
        Assert.Equal("[", state.SourceText);
    }

    private static JsonDocumentState State(string source)
    {
        var state = new JsonDocumentState();
        state.SetValidDocument(JsonNode.Parse(source), source);
        return state;
    }
}
