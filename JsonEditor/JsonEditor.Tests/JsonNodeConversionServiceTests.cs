using System.Text.Json;
using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonNodeConversionServiceTests
{
    private readonly JsonNodeConversionService service = new();
    private readonly JsonTreeService trees = new();

    [Theory]
    [InlineData("123456789012345678901234567890.123456789", JsonNodeType.String, JsonValueKind.String, "123456789012345678901234567890.123456789")]
    [InlineData("\"123456789012345678901234567890.123456789\"", JsonNodeType.Number, JsonValueKind.Number, "123456789012345678901234567890.123456789")]
    [InlineData("\"true\"", JsonNodeType.Boolean, JsonValueKind.True, "true")]
    [InlineData("false", JsonNodeType.String, JsonValueKind.String, "false")]
    [InlineData("null", JsonNodeType.String, JsonValueKind.String, "null")]
    [InlineData("123", JsonNodeType.Null, JsonValueKind.Null, "null")]
    [InlineData("123", JsonNodeType.Object, JsonValueKind.Object, "{}")]
    [InlineData("123", JsonNodeType.Array, JsonValueKind.Array, "[]")]
    public void ConvertsSupportedTypesWithoutLosingNumericPrecision(string source, JsonNodeType target, JsonValueKind kind, string expected)
    {
        var state = State(source);
        var plan = service.Prepare(state, trees.BuildTree(state.Root), target);
        Assert.False(plan.RequiresConfirmation);
        Assert.False(state.IsModified);
        var tree = service.Apply(plan);
        using var result = JsonDocument.Parse(state.SourceText);
        Assert.Equal(kind, result.RootElement.ValueKind);
        Assert.Equal(expected, kind == JsonValueKind.String ? result.RootElement.GetString() : result.RootElement.GetRawText());
        Assert.Equal(kind, tree.DataType);
        Assert.True(state.IsModified);
    }

    [Theory]
    [InlineData("\"abc\"", JsonNodeType.Number)]
    [InlineData("\"01\"", JsonNodeType.Number)]
    [InlineData("\"TRUE\"", JsonNodeType.Boolean)]
    [InlineData("1", JsonNodeType.Boolean)]
    [InlineData("null", JsonNodeType.Number)]
    [InlineData("[1]", JsonNodeType.Number)]
    public void RejectsInvalidConversionsWithoutModifyingState(string source, JsonNodeType target)
    {
        var state = State(source);
        var root = state.Root;
        Assert.Throws<ArgumentException>(() => service.Prepare(state, trees.BuildTree(root), target));
        Assert.Same(root, state.Root);
        Assert.Equal(source, state.SourceText);
        Assert.False(state.IsModified);
    }

    [Theory]
    [InlineData("{\"a\":null}", JsonNodeType.Array, "[]")]
    [InlineData("[1,{\"x\":2}]", JsonNodeType.Object, "{}")]
    [InlineData("[null]", JsonNodeType.Null, "null")]
    public void NonemptyContainersRequireExplicitConfirmation(string source, JsonNodeType target, string expected)
    {
        var state = State(source);
        var plan = service.Prepare(state, trees.BuildTree(state.Root), target);
        Assert.True(plan.RequiresConfirmation);
        Assert.Throws<InvalidOperationException>(() => service.Apply(plan));
        Assert.Equal(source, state.SourceText);
        Assert.False(state.IsModified);
        service.Apply(plan, confirmed: true);
        Assert.Equal(expected, state.SourceText);
        Assert.True(state.IsModified);
    }

    [Fact]
    public void ContainerToStringRequiresConfirmationAndPreservesJsonAsText()
    {
        var state = State("{\"nested\":[1]}");
        var plan = service.Prepare(state, trees.BuildTree(state.Root), JsonNodeType.String);
        Assert.True(plan.RequiresConfirmation);
        service.Apply(plan, true);
        Assert.Equal("{\"nested\":[1]}", state.Root!.GetValue<string>());
    }

    [Theory]
    [InlineData("{}", JsonNodeType.Array)]
    [InlineData("[]", JsonNodeType.Null)]
    [InlineData("[1]", JsonNodeType.Array)]
    public void EmptyOrSameTypeContainersDoNotRequireConfirmation(string source, JsonNodeType target)
    {
        var state = State(source);
        var plan = service.Prepare(state, trees.BuildTree(state.Root), target);
        Assert.False(plan.RequiresConfirmation);
        service.Apply(plan);
        if (source == "[1]") Assert.Equal("[1]", state.SourceText);
    }

    [Fact]
    public void NestedConversionPreservesUnrelatedValuesAndRebuildsTree()
    {
        var state = State("{\"a\":[\"123\",true],\"other\":987654321098765432109876543210}");
        var node = trees.BuildTree(state.Root).Children[0].Children[0];
        var root = service.Apply(service.Prepare(state, node, JsonNodeType.Number));
        Assert.Equal("{\"a\":[123,true],\"other\":987654321098765432109876543210}", state.SourceText);
        Assert.Equal("/a/0", root.Children[0].Children[0].JsonPointer);
    }

    [Fact]
    public void RejectsPlansWhenDocumentChangesOrPlanWasAlreadyApplied()
    {
        var state = State("{\"a\":1}");
        var plan = service.Prepare(state, trees.BuildTree(state.Root).Children[0], JsonNodeType.String);
        state.Root!["a"] = 2;
        Assert.Throws<InvalidOperationException>(() => service.Apply(plan));
        Assert.Equal("{\"a\":1}", state.SourceText);
        var fresh = State("null");
        plan = service.Prepare(fresh, trees.BuildTree(fresh.Root), JsonNodeType.Null);
        service.Apply(plan);
        Assert.Throws<InvalidOperationException>(() => service.Apply(plan));
    }

    private static JsonDocumentState State(string source)
    {
        var state = new JsonDocumentState();
        state.SetValidDocument(JsonNode.Parse(source), source);
        return state;
    }
}
