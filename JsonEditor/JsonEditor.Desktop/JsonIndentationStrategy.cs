using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Indentation;

namespace JsonEditor.Desktop;

/// <summary>Copies the previous line's indent and indents after an opening container.</summary>
public sealed class JsonIndentationStrategy : IIndentationStrategy
{
    public int IndentationSize { get; set; } = 2;
    public void IndentLine(TextDocument document, DocumentLine line)
    {
        if (line.PreviousLine is not { } previous) return;
        var previousText = document.GetText(previous);
        var whitespace = new string(previousText.TakeWhile(c => c is ' ' or '\t').ToArray());
        var trimmed = previousText.TrimEnd();
        if (trimmed.EndsWith('{') || trimmed.EndsWith('[')) whitespace += new string(' ', IndentationSize);
        var lineText = document.GetText(line);
        if (lineText.TrimStart().StartsWith('}') || lineText.TrimStart().StartsWith(']'))
            whitespace = whitespace.Length >= IndentationSize ? whitespace[..^IndentationSize] : string.Empty;
        var existing = lineText.TakeWhile(c => c is ' ' or '\t').Count();
        document.Replace(line.Offset, existing, whitespace);
    }

    public void IndentLines(TextDocument document, int beginLine, int endLine)
    {
        for (var line = beginLine; line <= endLine; line++) IndentLine(document, document.GetLineByNumber(line));
    }
}
