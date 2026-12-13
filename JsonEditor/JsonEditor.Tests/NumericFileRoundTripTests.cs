using System.Text.Json;
using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public sealed class NumericFileRoundTripTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "JsonEditorNumericTests", Guid.NewGuid().ToString("N"));
    public NumericFileRoundTripTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task EditingFormattingSearchingSavingAndHistoryPreserveNumericTokens()
    {
        const string original = "{\"big\":1234567890123456789012345678901234567890,\"decimal\":0.123456789012345678901234567890,\"exp\":-1.234567890123456789e+1000,\"zero\":-0}";
        const string replacement = "9.87654321098765432109876543210987654321e-9999";
        var path = Path.Combine(directory, "numbers.json");
        await File.WriteAllTextAsync(path, original);
        var service = new JsonFileService(new JsonValidationService());
        var state = await service.LoadAsync(path);
        var history = new JsonDocumentHistoryService();
        history.Reset(state);
        var tree = new JsonTreeService().BuildTree(state.Root);
        new JsonPrimitiveEditingService().Edit(state, tree.Children[1], JsonPrimitiveType.Number, replacement);
        history.Record(state);
        var formatted = new JsonFormattingService(new JsonValidationService()).Format(state.SourceText);
        state.SetValidDocument(JsonNode.Parse(formatted), formatted, true);
        history.Record(state);
        var result = Assert.Single(new JsonSearchService().Search(new JsonTreeService().BuildTree(state.Root), replacement,
            new() { Fields = JsonSearchFields.NumericValues, ExactMatch = true }));
        Assert.Equal("/decimal", result.JsonPointer);
        await service.SaveAsync(state);

        var reloaded = await service.LoadAsync(path);
        using var parsed = JsonDocument.Parse(reloaded.SourceText);
        Assert.Equal("1234567890123456789012345678901234567890", parsed.RootElement.GetProperty("big").GetRawText());
        Assert.Equal(replacement, parsed.RootElement.GetProperty("decimal").GetRawText());
        Assert.Equal("-1.234567890123456789e+1000", parsed.RootElement.GetProperty("exp").GetRawText());
        Assert.Equal("-0", parsed.RootElement.GetProperty("zero").GetRawText());
        history.Undo(state);
        history.Undo(state);
        Assert.Equal(original, state.SourceText);
        Assert.True(state.IsModified);
        history.Redo(state);
        history.Redo(state);
        Assert.Equal(formatted, state.SourceText);
        Assert.False(state.IsModified);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
