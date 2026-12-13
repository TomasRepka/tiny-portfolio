using System.Text.Json;
using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonFormattingServiceTests
{
    private readonly JsonFormattingService service = new(new JsonValidationService());

    [Fact]
    public void FormatsWithTwoSpacesByDefault()
    {
        var result = service.Format("{\"a\":[1,{\"b\":true}]}");
        Assert.Equal("{\n  \"a\": [\n    1,\n    {\n      \"b\": true\n    }\n  ]\n}", result.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(127)]
    public void SupportsConfigurableIndentation(int size)
    {
        var result = service.Format("{\"a\":1}", size).Replace("\r\n", "\n");
        Assert.Equal("{\n" + new string(' ', size) + "\"a\": 1\n}", result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(128)]
    public void RejectsUnsupportedIndentation(int size) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => service.Format("{}", size));

    [Fact]
    public void RoundTripPreservesNumbersOrderTypesAndUnicode()
    {
        const string input = "{\"z\":1234567890123456789012345678901234567890,\"decimal\":0.123456789012345678901234567890123456789,\"exponent\":-1.234567890123456789e+1000,\"text\":\"é 😀 漢字\\n\",\"array\":[true,null,\"123\"],\"a\":-0}";
        var pretty = service.Format(input);
        var compact = service.Minify(pretty);
        var prettyAgain = service.Format(compact);

        Assert.Equal(pretty, prettyAgain);
        using var document = JsonDocument.Parse(compact);
        var root = document.RootElement;
        Assert.Equal(new[] { "z", "decimal", "exponent", "text", "array", "a" }, root.EnumerateObject().Select(p => p.Name));
        Assert.Equal("1234567890123456789012345678901234567890", root.GetProperty("z").GetRawText());
        Assert.Equal("0.123456789012345678901234567890123456789", root.GetProperty("decimal").GetRawText());
        Assert.Equal("-1.234567890123456789e+1000", root.GetProperty("exponent").GetRawText());
        Assert.Equal("-0", root.GetProperty("a").GetRawText());
        Assert.Equal("é 😀 漢字\n", root.GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.String, root.GetProperty("array")[2].ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("array")[1].ValueKind);
        Assert.DoesNotContain("\n", compact);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("123456789012345678901234567890")]
    [InlineData("\"hello\"")]
    [InlineData("[]")]
    public void HandlesAllRootKinds(string source)
    {
        Assert.Equal(source, service.Minify(service.Format(source)));
    }

    [Theory]
    [InlineData("{\"x\":1,\"x\":2}")]
    [InlineData("[1,]")]
    [InlineData("/* comment */ null")]
    public void RejectsUnsupportedOrInvalidInput(string source)
    {
        Assert.Throws<JsonException>(() => service.Format(source));
        Assert.Throws<JsonException>(() => service.Minify(source));
    }
}
