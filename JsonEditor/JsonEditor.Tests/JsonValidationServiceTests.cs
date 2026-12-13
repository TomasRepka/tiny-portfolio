using JsonEditor.Core;

namespace JsonEditor.Tests;

public class JsonValidationServiceTests
{
    private readonly JsonValidationService service = new();

    [Theory]
    [InlineData("{}")]
    [InlineData("[1, true, null, \"text\"]")]
    [InlineData("\"text\"")]
    [InlineData("-1.25e+10")]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("null")]
    [InlineData("{\"a\":1,\"A\":2,\"nested\":{\"a\":3}}")]
    public void ValidatesAllRootTypes(string source)
    {
        Assert.Equal(JsonValidationStatus.Valid, service.Validate(source).Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"a\":}")]
    [InlineData("[1,]")]
    [InlineData("{\"a\":1,}")]
    [InlineData("{/* comment */\"a\":1}")]
    [InlineData("true false")]
    [InlineData("\"\\uD800\"")]
    public void RejectsInvalidJson(string source)
    {
        var result = service.Validate(source);
        Assert.Equal(JsonValidationStatus.Invalid, result.Status);
        Assert.False(string.IsNullOrEmpty(result.ErrorMessage));
        Assert.NotNull(result.LineNumber);
        Assert.NotNull(result.BytePositionInLine);
    }

    [Theory]
    [InlineData("{\"a\":1,\"a\":2}")]
    [InlineData("{\"outer\":{\"a\":1,\"\\u0061\":2}}")]
    [InlineData("[{\"a\":1,\"a\":2}]")]
    public void RejectsDuplicateDecodedNames(string source)
    {
        var result = service.Validate(source);
        Assert.Equal(JsonValidationStatus.Invalid, result.Status);
        Assert.Contains("Duplicate property", result.ErrorMessage);
    }

    [Fact]
    public void DuplicatePositionCountsUtf8Bytes()
    {
        var result = service.Validate("{\n  \"é\": 1, \"é\": 2\n}");
        Assert.Equal(1, result.LineNumber);
        Assert.Equal(11, result.BytePositionInLine);
    }

    [Fact]
    public void SupportsSixtyFourContainersButRejectsMore()
    {
        static string Nested(int count) => new string('[', count) + "null" + new string(']', count);
        Assert.Equal(JsonValidationStatus.Valid, service.Validate(Nested(64)).Status);
        var result = service.Validate(Nested(65));
        Assert.Equal(JsonValidationStatus.Invalid, result.Status);
        Assert.Equal(JsonValidationErrorCode.MaximumDepth, result.ErrorCode);
    }

    [Fact]
    public void DuplicateErrorsDoNotIncludePropertyContents()
    {
        var result = service.Validate("{\"sensitive-name\":1,\"sensitive-name\":2}");
        Assert.Equal(JsonValidationErrorCode.DuplicateProperty, result.ErrorCode);
        Assert.DoesNotContain("sensitive-name", result.ErrorMessage!);
    }

    [Fact]
    public void RejectsUnpairedUtf16Surrogates()
    {
        var result = service.Validate("\"\uD800\"");
        Assert.Equal(JsonValidationStatus.Invalid, result.Status);
        Assert.Equal(0, result.LineNumber);
        Assert.Equal(1, result.BytePositionInLine);
    }

    [Fact]
    public async Task LargeValidationCanBeCancelled()
    {
        var source = "[" + string.Concat(Enumerable.Repeat("0,", 1_000_000)) + "0]";
        using var cancellation = new CancellationTokenSource();
        var canceller = new Thread(() => { Thread.Sleep(10); cancellation.Cancel(); });
        canceller.Start();
        var work = Task.Run(() => service.Validate(source, cancellation.Token));
        try { await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work); }
        finally { canceller.Join(); }
    }

    [Theory]
    [InlineData("01")]
    [InlineData("-01")]
    [InlineData("+1")]
    [InlineData("1.")]
    [InlineData("1e")]
    [InlineData("1e+")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void RejectsNonJsonNumberSyntax(string source)
    {
        var result = service.Validate(source);
        Assert.Equal(JsonValidationStatus.Invalid, result.Status);
        Assert.Equal(JsonValidationErrorCode.MalformedJson, result.ErrorCode);
    }

    [Theory]
    [InlineData("-0")]
    [InlineData("0.00000000000000000000000000000000000000000001")]
    [InlineData("1e+999999")]
    [InlineData("-1.23456789012345678901234567890123456789E-9999")]
    public void AcceptsValidNumbersWithoutImposingFloatingPointRange(string source) =>
        Assert.Equal(JsonValidationStatus.Valid, service.Validate(source).Status);

    [Fact]
    public void DuplicateNamesAreScopedToTheirObjectAndComparedAfterUnescaping()
    {
        Assert.Equal(JsonValidationStatus.Valid, service.Validate("[{\"a\":1},{\"a\":2}]").Status);
        var duplicate = service.Validate("{\"outer\":{\"雪\":1,\"\\u96ea\":2}}");
        Assert.Equal(JsonValidationErrorCode.DuplicateProperty, duplicate.ErrorCode);
    }
}
