namespace JsonEditor.Desktop;

/// <summary>Finds matching JSON container delimiters outside quoted strings, including in incomplete text.</summary>
public static class JsonBracketScanner
{
    public static IReadOnlyList<(int Open, int Close)> FindPairs(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var stack = new Stack<(char Character, int Offset)>();
        var pairs = new List<(int Open, int Close)>();
        var inString = false;
        var escaped = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') { inString = true; continue; }
            if (c is '{' or '[') stack.Push((c, i));
            else if (c is '}' or ']')
            {
                if (stack.Count == 0) continue;
                var open = stack.Peek();
                if ((open.Character == '{' && c == '}') || (open.Character == '[' && c == ']'))
                {
                    stack.Pop();
                    pairs.Add((open.Offset, i));
                }
                else stack.Clear();
            }
        }
        return pairs;
    }
}
