using System.Runtime.ExceptionServices;
using System.Windows.Data;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using JsonEditor.Desktop;

namespace JsonEditor.Desktop.Tests;

public class JsonSourceViewTests
{
    [Fact]
    public void ScannerIgnoresDelimitersInEscapedStringsAndHandlesIncompleteText()
    {
        const string text = "{\"text\":\"[\\\"}\\\"]\",\"array\":[1,{\"x\":2}]}";
        var pairs = JsonBracketScanner.FindPairs(text);
        Assert.Equal(3, pairs.Count);
        Assert.Contains((0, text.Length - 1), pairs);
        Assert.Contains(pairs, p => text[p.Open] == '[' && text[p.Close] == ']');
        Assert.Empty(JsonBracketScanner.FindPairs("{[}") );
    }

    [Fact]
    public void IndentationAddsTwoSpacesAndAlignsClosingBracket()
    {
        var strategy = new JsonIndentationStrategy();
        var document = new TextDocument("{\n\n}");
        strategy.IndentLine(document, document.GetLineByNumber(2));
        Assert.Equal("{\n  \n}", document.Text);
        strategy.IndentLine(document, document.GetLineByNumber(3));
        Assert.Equal("{\n  \n}", document.Text);
    }

    [Fact]
    public void EditorInitializesAndBindsTextAndWrapOnStaThread()
    {
        RunSta(() =>
        {
            var source = new TestBinding { Text = "{\"a\":1}" };
            var view = new JsonSourceView { DataContext = source };
            BindingOperations.SetBinding(view, JsonSourceView.TextProperty, new Binding(nameof(TestBinding.Text)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            var editor = Assert.IsType<TextEditor>(view.FindName("Editor"));
            Assert.NotNull(editor.SyntaxHighlighting);
            Assert.True(editor.ShowLineNumbers);
            Assert.Equal(0, editor.Document.UndoStack.SizeLimit);
            Assert.Equal(source.Text, editor.Text);
            editor.Text = "[true]";
            Assert.Equal("[true]", source.Text);
            view.WordWrap = true;
            Assert.True(editor.WordWrap);
            view.FontSize = 18;
            view.IndentationSize = 4;
            Assert.Equal(18, editor.FontSize);
            Assert.Equal(4, editor.Options.IndentationSize);
        });
    }

    [Fact]
    public void TreeAndPropertyViewsInitializeOnStaThread()
    {
        RunSta(() =>
        {
            Assert.NotNull(new JsonTreeView());
            Assert.NotNull(new PropertyEditorView());
        });
    }

    [Fact]
    public void SourceLocatorHandlesUnicodeEscapesAndNestedValues()
    {
        const string source = "{\"雪\":{\"a/b\\\"\":[\"first\",123456789012345678901234567890]}}";
        const string pointer = "/雪/a~1b\"/1";
        Assert.True(JsonSourceLocator.TryLocate(source, pointer, false, out var offset, out var length));
        Assert.Equal("123456789012345678901234567890", source.Substring(offset, length));
        Assert.True(JsonSourceLocator.TryLocate(source, "/雪/a~1b\"", true, out offset, out length));
        Assert.Equal("\"a/b\\\"\"", source.Substring(offset, length));
        Assert.True(JsonSourceLocator.TryLocate(source, "/雪", false, out offset, out length));
        Assert.Equal("{", source.Substring(offset, length));
        Assert.False(JsonSourceLocator.TryLocate(source, "/missing", false, out _, out _));
    }

    [Fact]
    public void SourceLocatorHonorsCancellation()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => JsonSourceLocator.TryLocate("{}", "", false, out _, out _, cancellation.Token));
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception exception) { error = exception; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    private sealed class TestBinding { public string Text { get; set; } = string.Empty; }
}
