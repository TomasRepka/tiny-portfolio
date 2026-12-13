using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonObjectEditingServiceTests
{
    private readonly JsonObjectEditingService editor = new();
    private readonly JsonTreeService trees = new();

    [Fact]
    public void AddsNullAndEmptyNamesToEmptyObject()
    {
        var state = State("{}");
        editor.AddProperty(state, trees.BuildTree(state.Root), "", null);
        Assert.Equal("{\"\":null}", state.SourceText);
        Assert.True(state.IsModified);
        Assert.True(((JsonObject)state.Root!).ContainsKey(""));
    }

    [Fact]
    public void RenameAndReplacePreservePositionAndOtherValues()
    {
        var state = State("{\"a\":1,\"b\":null,\"c\":123456789012345678901234567890}");
        editor.RenameProperty(state, trees.BuildTree(state.Root), "b", "x/~");
        Assert.Equal(new[] { "a", "x/~", "c" }, ((JsonObject)state.Root!).Select(p => p.Key));
        editor.ReplacePropertyValue(state, trees.BuildTree(state.Root), "x/~", JsonNode.Parse("[1,{\"n\":null}]"));
        Assert.Equal(new[] { "a", "x/~", "c" }, ((JsonObject)state.Root!).Select(p => p.Key));
        Assert.Equal("123456789012345678901234567890", state.Root!["c"]!.ToJsonString());
        Assert.Equal("[1,{\"n\":null}]", state.Root["x/~"]!.ToJsonString());
    }

    [Fact]
    public void DeletesPropertyAndAllowsEmptyObject()
    {
        var state = State("{\"a\":null}");
        editor.DeleteProperty(state, trees.BuildTree(state.Root), "a");
        Assert.Equal("{}", state.SourceText);
        Assert.True(state.IsModified);
    }

    [Fact]
    public void DuplicatesUnderUniqueNameImmediatelyAfterOriginal()
    {
        var state = State("{\"a\":{\"x\":1},\"a copy\":null,\"a copy 2\":true,\"z\":0}");
        var name = editor.DuplicateProperty(state, trees.BuildTree(state.Root), "a");
        Assert.Equal("a copy 3", name);
        Assert.Equal(new[] { "a", "a copy 3", "a copy", "a copy 2", "z" }, ((JsonObject)state.Root!).Select(p => p.Key));
        Assert.True(JsonNode.DeepEquals(state.Root!["a"], state.Root[name]));
        Assert.NotSame(state.Root["a"], state.Root[name]);
    }

    [Fact]
    public void DuplicatesNullAndEditsNestedObject()
    {
        var state = State("{\"outer\":[{\"a\":null}],\"other\":1}");
        var target = trees.BuildTree(state.Root).Children[0].Children[0];
        Assert.Equal("a copy", editor.DuplicateProperty(state, target, "a"));
        Assert.Equal("{\"outer\":[{\"a\":null,\"a copy\":null}],\"other\":1}", state.SourceText);
    }

    [Theory]
    [InlineData("add")]
    [InlineData("rename")]
    [InlineData("delete")]
    [InlineData("duplicate")]
    [InlineData("replace")]
    public void RejectsCollisionsAndMissingPropertiesWithoutChangingState(string operation)
    {
        var state = State("{\"a\":1,\"b\":2}");
        var root = state.Root;
        var tree = trees.BuildTree(root);
        Assert.Throws<ArgumentException>(() =>
        {
            switch (operation)
            {
                case "add": editor.AddProperty(state, tree, "a", null); break;
                case "rename": editor.RenameProperty(state, tree, "a", "b"); break;
                case "delete": editor.DeleteProperty(state, tree, "missing"); break;
                case "duplicate": editor.DuplicateProperty(state, tree, "missing"); break;
                case "replace": editor.ReplacePropertyValue(state, tree, "missing", null); break;
            }
        });
        Assert.Same(root, state.Root);
        Assert.Equal("{\"a\":1,\"b\":2}", state.SourceText);
        Assert.False(state.IsModified);
    }

    [Fact]
    public void RejectsInvalidUnicodeAndStaleOrNonObjectNodes()
    {
        var state = State("{\"a\":1}");
        var tree = trees.BuildTree(state.Root);
        var bad = new string((char)0xd800, 1);
        Assert.Throws<ArgumentException>(() => editor.AddProperty(state, tree, bad, null));
        Assert.Throws<ArgumentException>(() => editor.AddProperty(state, tree, "new", JsonValue.Create(bad)));
        Assert.Throws<ArgumentException>(() => editor.AddProperty(state, tree.Children[0], "new", null));
        Assert.False(state.IsModified);
        editor.AddProperty(state, tree, "new", null);
        Assert.Throws<InvalidOperationException>(() => editor.DeleteProperty(state, tree, "a"));
        Assert.Equal("{\"a\":1,\"new\":null}", state.SourceText);
    }

    [Fact]
    public void AddingAnAlreadyParentedValueCopiesItWithoutModifyingItsOwner()
    {
        var source = JsonNode.Parse("{\"nested\":[1,null]}")!;
        var value = source["nested"]!;
        var state = State("{}");
        editor.AddProperty(state, trees.BuildTree(state.Root), "copy", value);
        Assert.Equal("{\"nested\":[1,null]}", source.ToJsonString());
        Assert.Equal("{\"copy\":[1,null]}", state.SourceText);
        Assert.NotSame(value, state.Root!["copy"]);
    }

    private static JsonDocumentState State(string source)
    {
        var state = new JsonDocumentState();
        state.SetValidDocument(JsonNode.Parse(source), source);
        return state;
    }
}
