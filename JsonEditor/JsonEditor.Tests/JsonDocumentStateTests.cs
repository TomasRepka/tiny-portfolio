using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonDocumentStateTests
{
    [Fact]
    public void NewStateIsUnloadedAndNotValidated()
    {
        var state = new JsonDocumentState();
        Assert.False(state.HasDocument);
        Assert.Null(state.Root);
        Assert.Null(state.OriginalFilePath);
        Assert.Equal(string.Empty, state.SourceText);
        Assert.False(state.IsModified);
        Assert.Equal(JsonValidationStatus.NotValidated, state.Validation.Status);
        Assert.False(state.HasLastValidDocument);
        Assert.Null(state.LastValidDocument);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("\"text\"")]
    [InlineData("true")]
    [InlineData("null")]
    public void ValidRootsIncludingNullAreLoaded(string json)
    {
        var state = new JsonDocumentState();
        var root = JsonNode.Parse(json);
        state.SetValidDocument(root, json);
        Assert.True(state.HasDocument);
        Assert.True(state.HasLastValidDocument);
        Assert.True(JsonNode.DeepEquals(root, state.Root));
        Assert.True(JsonNode.DeepEquals(root, state.LastValidDocument));
        Assert.Equal(json, state.SourceText);
        Assert.Equal(JsonValidationStatus.Valid, state.Validation.Status);
        Assert.False(state.IsModified);
    }

    [Fact]
    public void InvalidSourceRetainsIndependentLastValidSnapshot()
    {
        var state = new JsonDocumentState();
        var root = JsonNode.Parse("{\"a\":1}")!;
        state.SetValidDocument(root, "{\"a\":1}");
        root["a"] = 2;
        var error = new JsonValidationResult(JsonValidationStatus.Invalid, "Invalid JSON", 0, 1);
        state.SetInvalidSource("{", error);
        Assert.True(state.HasDocument);
        Assert.True(state.HasLastValidDocument);
        Assert.Equal(1, state.LastValidDocument!["a"]!.GetValue<int>());
        Assert.Equal(2, state.Root!["a"]!.GetValue<int>());
        Assert.Equal("{", state.SourceText);
        Assert.True(state.IsModified);
        Assert.Equal(error, state.Validation);
    }

    [Fact]
    public void InvalidSourceBeforeAnyValidDocumentRemainsUnloaded()
    {
        var state = new JsonDocumentState();
        state.SetInvalidSource("{", new(JsonValidationStatus.Invalid, "Invalid JSON"));
        Assert.False(state.HasDocument);
        Assert.False(state.HasLastValidDocument);
        Assert.True(state.IsModified);
    }
}
