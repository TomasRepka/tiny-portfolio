using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonArrayEditingServiceTests
{
    private readonly JsonArrayEditingService editor = new();
    private readonly JsonTreeService trees = new();

    [Fact]
    public void AppendAndInsertSupportEmptyArraysAndMixedValues()
    {
        var state = State("[]");
        var tree = editor.AppendItem(state, trees.BuildTree(state.Root), null);
        tree = editor.InsertItem(state, tree, 0, JsonNode.Parse("{\"a\":[true,123456789012345678901234567890]}"));
        tree = editor.InsertItem(state, tree, 2, JsonValue.Create("text"));
        Assert.Equal("[{\"a\":[true,123456789012345678901234567890]},null,\"text\"]", state.SourceText);
        Assert.True(state.IsModified);
        Assert.Equal(new int?[] { 0, 1, 2 }, tree.Children.Select(n => n.ArrayIndex));
        Assert.Equal("$[0][\"a\"][1]", tree.Children[0].Children[0].Children[1].Path);
        Assert.Equal("/0/a/1", tree.Children[0].Children[0].Children[1].JsonPointer);
    }

    [Fact]
    public void DuplicateCreatesIndependentNestedCopyAndHandlesNull()
    {
        var state = State("[{\"a\":[1]},null]");
        var tree = editor.DuplicateItem(state, trees.BuildTree(state.Root), 0);
        Assert.Equal("[{\"a\":[1]},{\"a\":[1]},null]", state.SourceText);
        Assert.NotSame(state.Root![0], state.Root[1]);
        tree = editor.DuplicateItem(state, tree, 2);
        Assert.Equal("[{\"a\":[1]},{\"a\":[1]},null,null]", state.SourceText);
        Assert.Equal("/3", tree.Children[3].JsonPointer);
    }

    [Fact]
    public void MoveAndDeleteRecalculateNestedPaths()
    {
        var state = State("{\"items\":[{\"x\":1},[2],null],\"other\":true}");
        var root = trees.BuildTree(state.Root);
        root = editor.MoveItemDown(state, root.Children[0], 0);
        Assert.Equal("$[\"items\"][1][\"x\"]", root.Children[0].Children[1].Children[0].Path);
        root = editor.MoveItemUp(state, root.Children[0], 2);
        Assert.Equal("/items/2/x", root.Children[0].Children[2].Children[0].JsonPointer);
        root = editor.DeleteItem(state, root.Children[0], 0);
        Assert.Equal("{\"items\":[null,{\"x\":1}],\"other\":true}", state.SourceText);
        Assert.Equal(1, root.Children[0].Children[1].ArrayIndex);
        Assert.Equal("/items/1/x", root.Children[0].Children[1].Children[0].JsonPointer);
    }

    [Theory]
    [InlineData("insert", -1)]
    [InlineData("insert", 2)]
    [InlineData("delete", -1)]
    [InlineData("delete", 1)]
    [InlineData("duplicate", 1)]
    [InlineData("up", 0)]
    [InlineData("down", 0)]
    public void RejectsBoundaryOperationsWithoutChangingDocument(string operation, int index)
    {
        var state = State("[1]");
        var tree = trees.BuildTree(state.Root);
        var oldRoot = state.Root;
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            switch (operation)
            {
                case "insert": editor.InsertItem(state, tree, index, null); break;
                case "delete": editor.DeleteItem(state, tree, index); break;
                case "duplicate": editor.DuplicateItem(state, tree, index); break;
                case "up": editor.MoveItemUp(state, tree, index); break;
                case "down": editor.MoveItemDown(state, tree, index); break;
            }
        });
        Assert.Same(oldRoot, state.Root);
        Assert.Equal("[1]", state.SourceText);
        Assert.False(state.IsModified);
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("duplicate")]
    [InlineData("up")]
    [InlineData("down")]
    public void EmptyArrayRejectsItemOperations(string operation)
    {
        var state = State("[]");
        var tree = trees.BuildTree(state.Root);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            switch (operation)
            {
                case "delete": editor.DeleteItem(state, tree, 0); break;
                case "duplicate": editor.DuplicateItem(state, tree, 0); break;
                case "up": editor.MoveItemUp(state, tree, 0); break;
                case "down": editor.MoveItemDown(state, tree, 0); break;
            }
        });
        Assert.False(state.IsModified);
        Assert.Equal("[]", state.SourceText);
    }

    [Fact]
    public void RejectsStaleNodesInvalidValuesAndNonArrays()
    {
        var state = State("[1]");
        var tree = trees.BuildTree(state.Root);
        var invalid = new string((char)0xd800, 1);
        Assert.Throws<ArgumentException>(() => editor.AppendItem(state, tree, JsonValue.Create(invalid)));
        Assert.Throws<ArgumentException>(() => editor.AppendItem(state, tree.Children[0], null));
        var refreshed = editor.AppendItem(state, tree, null);
        Assert.Throws<InvalidOperationException>(() => editor.DeleteItem(state, tree, 0));
        Assert.Equal("[1,null]", state.SourceText);
        Assert.Equal(2, refreshed.Children.Count);
    }

    private static JsonDocumentState State(string source)
    {
        var state = new JsonDocumentState();
        state.SetValidDocument(JsonNode.Parse(source), source);
        return state;
    }
}
