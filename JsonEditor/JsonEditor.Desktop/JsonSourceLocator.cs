using System.Text;
using System.Text.Json;

namespace JsonEditor.Desktop;

/// <summary>Maps a JSON Pointer to the source token, returning UTF-16 editor offsets.</summary>
public static class JsonSourceLocator
{
    public static bool TryLocate(string source, string pointer, bool propertyName, out int offset, out int length, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(pointer);
        offset = length = 0;
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var bytes = new UTF8Encoding(false, true).GetBytes(source);
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 64 });
            cancellationToken.ThrowIfCancellationRequested();
            if (!reader.Read() || !Find(ref reader, bytes, "", pointer, propertyName, cancellationToken, out var start, out var end)) return false;
            offset = Encoding.UTF8.GetCharCount(bytes.AsSpan(0, start));
            length = Encoding.UTF8.GetCharCount(bytes.AsSpan(start, end - start));
            return true;
        }
        catch (JsonException) { return false; }
        catch (EncoderFallbackException) { return false; }
    }

    private static bool Find(ref Utf8JsonReader reader, byte[] bytes, string current, string target, bool propertyName, CancellationToken cancellationToken, out int start, out int end)
    {
        start = end = 0;
        cancellationToken.ThrowIfCancellationRequested();
        if (current == target && (!propertyName || current.Length == 0))
        {
            start = checked((int)reader.TokenStartIndex);
            end = reader.TokenType is JsonTokenType.StartArray or JsonTokenType.StartObject ? start + 1 : checked((int)reader.BytesConsumed);
            return true;
        }
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName) return false;
                var name = reader.GetString()!;
                var child = current + "/" + name.Replace("~", "~0").Replace("/", "~1");
                if (propertyName && child == target)
                {
                    start = checked((int)reader.TokenStartIndex);
                    end = FindStringEnd(bytes, start);
                    return true;
                }
                if (!reader.Read()) return false;
                if (Find(ref reader, bytes, child, target, propertyName, cancellationToken, out start, out end)) return true;
            }
        }
        else if (reader.TokenType == JsonTokenType.StartArray)
        {
            var index = 0;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                var child = current + "/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (Find(ref reader, bytes, child, target, propertyName, cancellationToken, out start, out end)) return true;
                index++;
            }
        }
        return false;
    }

    private static int FindStringEnd(byte[] bytes, int start)
    {
        var escaped = false;
        for (var i = start + 1; i < bytes.Length; i++)
        {
            if (escaped) { escaped = false; continue; }
            if (bytes[i] == (byte)'\\') { escaped = true; continue; }
            if (bytes[i] == (byte)'"') return i + 1;
        }
        return bytes.Length;
    }
}
