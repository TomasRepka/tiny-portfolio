using System.Text;
using System.Text.Json;

namespace JsonEditor.Core;

/// <summary>Validates strict JSON with at most 64 nested objects and arrays.</summary>
public sealed class JsonValidationService : IJsonValidationService
{
    public const int MaximumNestingDepth = 64;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public JsonValidationResult Validate(string sourceText) => Validate(sourceText, CancellationToken.None);

    public JsonValidationResult Validate(string sourceText, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        cancellationToken.ThrowIfCancellationRequested();

        byte[] bytes;
        try
        {
            bytes = StrictUtf8.GetBytes(sourceText);
        }
        catch (EncoderFallbackException exception)
        {
            var prefix = StrictUtf8.GetBytes(sourceText.AsSpan(0, exception.Index).ToString());
            var (line, position) = GetPosition(prefix, prefix.Length);
            return new(JsonValidationStatus.Invalid, "Source contains an invalid Unicode character.", line, position, JsonValidationErrorCode.InvalidUnicode);
        }

        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions
        {
            MaxDepth = MaximumNestingDepth,
            CommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false
        });
        var scopes = new Stack<HashSet<string>?>();
        var tokenCount = 0;
        try
        {
            while (reader.Read())
            {
                if ((tokenCount++ & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                        scopes.Push(new HashSet<string>(StringComparer.Ordinal));
                        break;
                    case JsonTokenType.StartArray:
                        scopes.Push(null);
                        break;
                    case JsonTokenType.EndObject:
                    case JsonTokenType.EndArray:
                        scopes.Pop();
                        break;
                    case JsonTokenType.PropertyName:
                        var name = reader.GetString()!;
                        if (!scopes.Peek()!.Add(name))
                        {
                            var (line, position) = GetPosition(bytes, reader.TokenStartIndex);
                            return new(JsonValidationStatus.Invalid, "Duplicate property names are not supported.", line, position, JsonValidationErrorCode.DuplicateProperty);
                        }
                        break;
                    case JsonTokenType.String:
                        // Force decoding so invalid escaped surrogate pairs cannot be accepted silently.
                        _ = reader.GetString();
                        break;
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            return JsonValidationResult.Valid;
        }
        catch (JsonException exception)
        {
            var depthExceeded = exception.Message.Contains("maximum configured depth", StringComparison.OrdinalIgnoreCase);
            return new(JsonValidationStatus.Invalid, depthExceeded ? "Maximum JSON nesting depth exceeded." : "Malformed JSON.",
                exception.LineNumber, exception.BytePositionInLine, depthExceeded ? JsonValidationErrorCode.MaximumDepth : JsonValidationErrorCode.MalformedJson);
        }
        catch (InvalidOperationException)
        {
            var (line, position) = GetPosition(bytes, reader.TokenStartIndex);
            return new(JsonValidationStatus.Invalid, "Source contains invalid Unicode.", line, position, JsonValidationErrorCode.InvalidUnicode);
        }
    }

    private static (long Line, long BytePosition) GetPosition(ReadOnlySpan<byte> bytes, long offset)
    {
        long line = 0;
        long position = 0;
        for (var i = 0; i < offset; i++)
        {
            if (bytes[i] == (byte)'\n') { line++; position = 0; }
            else { position++; }
        }
        return (line, position);
    }
}
