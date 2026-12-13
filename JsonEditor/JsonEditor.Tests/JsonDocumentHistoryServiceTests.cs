using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonDocumentHistoryServiceTests
{
    [Fact]
    public void MixedEditsUndoAndRedoThroughValidAndInvalidStates()
    {
        var state = State("{\"a\":1,\"items\":[]}");
        var history = new JsonDocumentHistoryService();
        var trees = new JsonTreeService();
        history.Reset(state);

        new JsonPrimitiveEditingService().Edit(state, trees.BuildTree(state.Root).Children[0], JsonPrimitiveType.Number, "123456789012345678901234567890");
        history.Record(state);
        var primitive = state.SourceText;
        new JsonObjectEditingService().AddProperty(state, trees.BuildTree(state.Root), "extra", null);
        history.Record(state);
        var added = state.SourceText;
        new JsonArrayEditingService().AppendItem(state, trees.BuildTree(state.Root).Children[1], JsonNode.Parse("{\"x\":true}"));
        history.Record(state);
        var array = state.SourceText;
        var conversion = new JsonNodeConversionService();
        conversion.Apply(conversion.Prepare(state, trees.BuildTree(state.Root).Children[2], JsonNodeType.String));
        history.Record(state);
        var converted = state.SourceText;
        var formatted = new JsonFormattingService(new JsonValidationService()).Format(converted);
        state.SetValidDocument(JsonNode.Parse(formatted), formatted, true);
        history.Record(state);
        state.SetInvalidSource("{", new(JsonValidationStatus.Invalid, "bad", 0, 1));
        history.Record(state);
        Assert.Equal(JsonValidationStatus.Invalid, state.Validation.Status);

        history.Undo(state); Assert.Equal(formatted, state.SourceText);
        history.Undo(state); Assert.Equal(converted, state.SourceText);
        history.Undo(state); Assert.Equal(array, state.SourceText);
        history.Undo(state); Assert.Equal(added, state.SourceText);
        history.Undo(state); Assert.Equal(primitive, state.SourceText);
        history.Undo(state); Assert.Equal("{\"a\":1,\"items\":[]}", state.SourceText);
        Assert.False(history.CanUndo);
        for (var i = 0; i < 6; i++) history.Redo(state);
        Assert.Equal("{", state.SourceText);
        Assert.Equal(JsonValidationStatus.Invalid, state.Validation.Status);
        Assert.Equal("123456789012345678901234567890", state.Root!["a"]!.ToJsonString());
        Assert.True(state.HasLastValidDocument);
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void CoalescesTypingAndNewEditsDiscardRedo()
    {
        var state = State("1");
        var history = new JsonDocumentHistoryService();
        history.Reset(state);
        Set(state, "12"); history.Record(state);
        Set(state, "123"); history.Record(state, coalesceWithPrevious: true);
        Assert.Equal(2, history.Count);
        history.Undo(state); Assert.Equal("1", state.SourceText);
        Assert.True(history.CanRedo);
        Set(state, "4"); history.Record(state, coalesceWithPrevious: true);
        Assert.False(history.CanRedo);
        history.Undo(state); Assert.Equal("1", state.SourceText);
    }

    [Fact]
    public void LimitsCountAndEstimatedBytesIncludingOversizedSnapshots()
    {
        var state = State("0");
        var history = new JsonDocumentHistoryService(maxEntries: 3, maxBytes: 1000);
        history.Reset(state);
        for (var i = 1; i < 10; i++) { Set(state, i.ToString()); history.Record(state); }
        Assert.Equal(3, history.Count);
        Assert.InRange(history.EstimatedBytes, 0, 1000);
        history.Undo(state); history.Undo(state);
        Assert.Equal("7", state.SourceText);
        Set(state, "\"" + new string('x', 1000) + "\"");
        history.Record(state);
        Assert.Equal(0, history.Count);
        Assert.Equal(0, history.EstimatedBytes);
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void RestoresValidNullAndUnloadedStatesDistinctly()
    {
        var state = new JsonDocumentState();
        var history = new JsonDocumentHistoryService();
        history.Reset(state);
        Set(state, "null"); history.Record(state);
        history.Undo(state); Assert.False(state.HasDocument);
        history.Redo(state); Assert.True(state.HasDocument);
        Assert.Null(state.Root);
        Assert.True(state.HasLastValidDocument);
        Assert.Null(state.LastValidDocument);
    }

    [Fact]
    public void OversizedSourceDoesNotEnterBoundedHistory()
    {
        var source = "\"" + new string('x', 9_000_000) + "\"";
        var state = State(source);
        var history = new JsonDocumentHistoryService();
        history.Reset(state);
        Assert.Equal(0, history.Count);
        Assert.Equal(0, history.EstimatedBytes);
        Assert.False(history.CanUndo);
    }

    private static JsonDocumentState State(string source)
    {
        var state = new JsonDocumentState();
        state.SetValidDocument(JsonNode.Parse(source), source);
        return state;
    }
    private static void Set(JsonDocumentState state, string source) => state.SetValidDocument(JsonNode.Parse(source), source, true);
}
