using System.Text.Json;
using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonTreeServiceTests
{
    private readonly JsonTreeService service = new();

    [Fact]
    public void BuildsObjectsArraysAndPrimitiveChildrenWithParents()
    {
        var root = service.BuildTree(JsonNode.Parse("{\"a\":[1,\"hello\",true,false,null,{},[]]}"));
        Assert.Null(root.Parent);
        Assert.Null(root.Name);
        Assert.Null(root.ArrayIndex);
        Assert.Equal("$", root.Path);
        Assert.Equal("", root.JsonPointer);
        Assert.Equal(JsonValueKind.Object, root.DataType);
        var array = Assert.Single(root.Children);
        Assert.Same(root, array.Parent);
        Assert.Equal("a", array.Name);
        Assert.Null(array.ArrayIndex);
        Assert.Equal("$[\"a\"]", array.Path);
        Assert.Equal("/a", array.JsonPointer);
        Assert.Equal(JsonValueKind.Array, array.DataType);
        Assert.Equal(new[] { JsonValueKind.Number, JsonValueKind.String, JsonValueKind.True, JsonValueKind.False, JsonValueKind.Null, JsonValueKind.Object, JsonValueKind.Array }, array.Children.Select(n => n.DataType));
        Assert.Equal(new[] { "1", "hello", "true", "false", "null", "{…}", "[…]" }, array.Children.Select(n => n.DisplayValue));
        for (var i = 0; i < array.Children.Count; i++)
        {
            var child = array.Children[i];
            Assert.Same(array, child.Parent);
            Assert.Equal(i, child.ArrayIndex);
            Assert.Null(child.Name);
            Assert.Equal($"$[\"a\"][{i}]", child.Path);
            Assert.Equal($"/a/{i}", child.JsonPointer);
        }
    }

    [Fact]
    public void EscapesSpecialPropertyNamesForEachPathFormat()
    {
        const string name = "a/b~c.\"\\\n雪";
        var model = new JsonObject { [name] = new JsonObject { [""] = 1 } };
        var child = Assert.Single(service.BuildTree(model).Children);
        Assert.Equal(name, child.Name);
        Assert.Equal("$[" + JsonSerializer.Serialize(name) + "]", child.Path);
        Assert.Equal("/a~1b~0c.\"\\\n雪", child.JsonPointer);
        var empty = Assert.Single(child.Children);
        Assert.Equal("", empty.Name);
        Assert.Equal(child.Path + "[\"\"]", empty.Path);
        Assert.Equal(child.JsonPointer + "/", empty.JsonPointer);
    }

    [Fact]
    public void BuildsDeepTreeWithoutEagerRecursion()
    {
        const int depth = 64;
        var source = new string('[', depth) + "null" + new string(']', depth);
        var root = service.BuildTree(JsonNode.Parse(source));
        var node = root;
        for (var i = 0; i < depth; i++)
        {
            var child = Assert.Single(node.Children);
            Assert.Same(node, child.Parent);
            node = child;
        }
        Assert.Equal(JsonValueKind.Null, node.DataType);
        Assert.Equal("$" + string.Concat(Enumerable.Repeat("[0]", depth)), node.Path);
        Assert.Equal(string.Concat(Enumerable.Repeat("/0", depth)), node.JsonPointer);
        Assert.Empty(node.Children);
    }

    [Fact]
    public void ChildrenAreLazilyCreatedAndCached()
    {
        var model = new JsonArray(1);
        var root = service.BuildTree(model);
        model.Add(2);
        var children = root.Children;
        Assert.Equal(2, children.Count);
        Assert.Same(children, root.Children);
        model.Add(3);
        Assert.Equal(2, root.Children.Count);
        Assert.Equal(3, service.BuildTree(model).Children.Count);
    }

    [Theory]
    [InlineData("null", JsonValueKind.Null, "null")]
    [InlineData("\"text\"", JsonValueKind.String, "text")]
    [InlineData("123456789012345678901234567890", JsonValueKind.Number, "123456789012345678901234567890")]
    public void SupportsPrimitiveAndNullRoots(string source, JsonValueKind kind, string display)
    {
        var root = service.BuildTree(JsonNode.Parse(source));
        Assert.Equal(kind, root.DataType);
        Assert.Equal(display, root.DisplayValue);
        Assert.Empty(root.Children);
    }
}
