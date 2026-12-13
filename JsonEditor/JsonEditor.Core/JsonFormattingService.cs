using System.Buffers;
using System.Text;
using System.Text.Json;

namespace JsonEditor.Core;

/// <summary>Formats validated JSON without converting its numbers to floating point.</summary>
public sealed class JsonFormattingService
{
    private readonly IJsonValidationService validationService;

    public JsonFormattingService(IJsonValidationService validationService)
    {
        this.validationService = validationService ?? throw new ArgumentNullException(nameof(validationService));
    }

    /// <summary>Formats JSON with the specified number of spaces per nesting level (1–127).</summary>
    public string Format(string sourceText, int indentationSize = 2)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(indentationSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(indentationSize, 127);
        return Write(sourceText, indented: true, indentationSize);
    }

    /// <summary>Removes insignificant whitespace from JSON.</summary>
    public string Minify(string sourceText) => Write(sourceText, indented: false, indentationSize: 2);

    private string Write(string sourceText, bool indented, int indentationSize)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        var validation = validationService.Validate(sourceText);
        if (validation.Status != JsonValidationStatus.Valid)
            throw new JsonException(validation.ErrorMessage, null, validation.LineNumber, validation.BytePositionInLine);

        using var document = JsonDocument.Parse(sourceText, new JsonDocumentOptions
        {
            MaxDepth = JsonValidationService.MaximumNestingDepth
        });
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions
        {
            Indented = indented,
            IndentSize = indentationSize,
            MaxDepth = JsonValidationService.MaximumNestingDepth
        }))
        {
            WriteElement(writer, document.RootElement);
            writer.Flush();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteElement(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject())
                {
                    writer.WritePropertyName(property.Name);
                    WriteElement(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray()) WriteElement(writer, item);
                writer.WriteEndArray();
                break;
            case JsonValueKind.Number:
                // JsonElement writes the original JSON number token without converting it.
                element.WriteTo(writer);
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }
}
