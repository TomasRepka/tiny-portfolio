using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonSearchServiceTests
{
    private readonly JsonSearchService search = new();
    private readonly JsonTreeService trees = new();

    [Fact]
    public void SearchesNestedNamesAndUnicodeValuesInDocumentOrder()
    {
        var root = Tree("{\"École\":{\"items\":[{\"label\":\"ÉLÈVE 雪\"},{\"name\":\"élève\"}]},\"other\":null}");
        var names = search.Search(root, "éCO", new() { Fields = JsonSearchFields.PropertyNames });
        var name = Assert.Single(names);
        Assert.Equal("/École", name.JsonPointer);
        Assert.Equal("{…}", name.DisplayValue);
        var values = search.Search(root, "élève", new() { Fields = JsonSearchFields.StringValues });
        Assert.Equal(new[] { "/École/items/0/label", "/École/items/1/name" }, values.Select(v => v.JsonPointer));
        Assert.Equal("ÉLÈVE 雪", values[0].DisplayValue);
        Assert.Equal("élève", values[1].DisplayValue);
    }

    [Fact]
    public void SearchesNumbersAndBooleansWithoutConvertingNumbers()
    {
        var root = Tree("[123456789012345678901234567890.1234567890123456789,true,false,\"true\"]");
        var numbers = search.Search(root, "901234567890.123456789", new() { Fields = JsonSearchFields.NumericValues });
        var number = Assert.Single(numbers);
        Assert.Equal("$[0]", number.Path);
        Assert.Equal("123456789012345678901234567890.1234567890123456789", number.DisplayValue);
        var booleans = search.Search(root, "TRUE", new() { Fields = JsonSearchFields.BooleanValues, ExactMatch = true });
        Assert.Equal("/1", Assert.Single(booleans).JsonPointer);
        Assert.Equal("true", booleans[0].DisplayValue);
    }

    [Fact]
    public void ExactAndCaseSensitiveOptionsApplyToNamesAndValues()
    {
        var root = Tree("{\"Name\":\"Alpha\",\"name\":\"alphabet\",\"empty\":\"\"}");
        var options = new JsonSearchOptions { Fields = JsonSearchFields.PropertyNames | JsonSearchFields.StringValues, ExactMatch = true, CaseSensitive = true };
        Assert.Equal("/Name", Assert.Single(search.Search(root, "Name", options)).JsonPointer);
        Assert.Equal("/name", Assert.Single(search.Search(root, "name", options)).JsonPointer);
        Assert.Empty(search.Search(root, "alpha", options));
        Assert.Equal("/Name", Assert.Single(search.Search(root, "Alpha", options)).JsonPointer);
        Assert.Equal("/empty", Assert.Single(search.Search(root, "", options)).JsonPointer);
        Assert.Empty(search.Search(root, ""));
    }

    [Fact]
    public void SearchesPathsIncludingEscapedPropertyNames()
    {
        var root = Tree("{\"a/b\":{\"quote\\\"\":[0,1]}}");
        var target = root.Children[0].Children[0].Children[1];
        var result = Assert.Single(search.Search(root, target.Path, new() { Fields = JsonSearchFields.Paths, ExactMatch = true }));
        Assert.Equal(target.Path, result.Path);
        Assert.Equal("/a~1b/quote\"/1", result.JsonPointer);
        Assert.Equal("1", result.DisplayValue);
        Assert.Equal(JsonSearchFields.Paths, result.MatchedFields);
        Assert.Contains(search.Search(root, "a/b", new() { Fields = JsonSearchFields.Paths }), x => x.JsonPointer == "/a~1b");
    }

    [Fact]
    public void ANodeMatchingSeveralFieldsAppearsOnlyOnce()
    {
        var root = Tree("{\"same\":\"same\"}");
        var result = Assert.Single(search.Search(root, "same"));
        Assert.Equal(JsonSearchFields.PropertyNames | JsonSearchFields.StringValues | JsonSearchFields.Paths, result.MatchedFields);
        Assert.Equal("same", result.MatchedText);
    }

    [Fact]
    public void SearchDoesNotChangeDocumentModel()
    {
        var json = "{\"z\":[null,true,1.234567890123456789,\"雪\"],\"a\":{\"x\":1}}";
        var model = JsonNode.Parse(json)!;
        var snapshot = model.DeepClone();
        var root = trees.BuildTree(model);
        _ = search.Search(root, "z");
        _ = search.Search(root, "null", new() { Fields = JsonSearchFields.StringValues });
        Assert.True(JsonNode.DeepEquals(snapshot, model));
        Assert.Equal(json, model.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    [Fact]
    public void SearchesRootValuesAndDoesNotTreatNullAsString()
    {
        Assert.Equal("$", Assert.Single(search.Search(Tree("123"), "123", new() { Fields = JsonSearchFields.NumericValues })).Path);
        Assert.Empty(search.Search(Tree("null"), "null", new() { Fields = JsonSearchFields.StringValues }));
        Assert.Equal("$", Assert.Single(search.Search(Tree("null"), "$", new() { Fields = JsonSearchFields.Paths })).Path);
    }

    [Fact]
    public async Task LargeSearchCanBeCancelled()
    {
        var source = "[" + string.Concat(Enumerable.Repeat("0,", 500_000)) + "0]";
        var root = Tree(source);
        using var cancellation = new CancellationTokenSource();
        var canceller = new Thread(() => { Thread.Sleep(10); cancellation.Cancel(); });
        canceller.Start();
        var work = Task.Run(() => search.Search(root, "never-matches", cancellationToken: cancellation.Token));
        try { await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work); }
        finally { canceller.Join(); }
    }

    [Fact]
    public void SearchFieldSelectionAndUnicodeComparisonAreOrdinal()
    {
        var root = Tree("{\"a\":\"é\",\"b\":\"e\\u0301\",\"flag\":false}");
        Assert.Empty(search.Search(root, "é", new() { Fields = JsonSearchFields.None }));
        var exact = search.Search(root, "é", new() { Fields = JsonSearchFields.StringValues, ExactMatch = true });
        Assert.Equal("/a", Assert.Single(exact).JsonPointer);
        Assert.Equal("/b", Assert.Single(search.Search(root, "e\u0301", new() { Fields = JsonSearchFields.StringValues, ExactMatch = true })).JsonPointer);
        Assert.Throws<ArgumentOutOfRangeException>(() => search.Search(root, "x", new() { Fields = (JsonSearchFields)128 }));
    }

    private JsonTreeNode Tree(string source) => trees.BuildTree(JsonNode.Parse(source));
}
