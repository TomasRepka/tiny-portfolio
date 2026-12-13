using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Xml;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Rendering;

namespace JsonEditor.Desktop;

public partial class JsonSourceView : UserControl
{
    private const int StructureScanLimit = 5_000_000;
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(JsonSourceView),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, TextChanged));
    public static readonly DependencyProperty WordWrapProperty = DependencyProperty.Register(
        nameof(WordWrap), typeof(bool), typeof(JsonSourceView), new PropertyMetadata(false, WordWrapChanged));
    public static readonly DependencyProperty IndentationSizeProperty = DependencyProperty.Register(
        nameof(IndentationSize), typeof(int), typeof(JsonSourceView), new PropertyMetadata(2, IndentationSizeChanged));

    private readonly FoldingManager folding;
    private readonly DispatcherTimer updateTimer;
    private readonly JsonBracketRenderer bracketRenderer = new();
    private IReadOnlyList<(int Open, int Close)> pairs = Array.Empty<(int, int)>();
    private bool updatingText;
    private readonly JsonIndentationStrategy indentation = new();

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public bool WordWrap { get => (bool)GetValue(WordWrapProperty); set => SetValue(WordWrapProperty, value); }
    public int IndentationSize { get => (int)GetValue(IndentationSizeProperty); set => SetValue(IndentationSizeProperty, value); }
    public void FocusEditor() => Editor.TextArea.Focus();

    public JsonSourceView()
    {
        InitializeComponent();
        Editor.Document.UndoStack.SizeLimit = 0;
        Editor.PreviewKeyDown += Editor_PreviewKeyDown;
        Editor.Options.ConvertTabsToSpaces = true;
        Editor.Options.IndentationSize = 2;
        Editor.TextArea.IndentationStrategy = indentation;
        using var xml = XmlReader.Create(new StringReader(HighlightingDefinition));
        Editor.SyntaxHighlighting = HighlightingLoader.Load(xml, HighlightingManager.Instance);
        folding = FoldingManager.Install(Editor.TextArea);
        Editor.TextArea.TextView.BackgroundRenderers.Add(bracketRenderer);
        updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        updateTimer.Tick += (_, _) => { updateTimer.Stop(); UpdateStructure(); };
        Editor.TextChanged += (_, _) =>
        {
            if (!updatingText) SetCurrentValue(TextProperty, Editor.Text);
            updateTimer.Stop();
            updateTimer.Start();
            // Stale offsets must not be used while waiting for the next scan.
            pairs = Array.Empty<(int, int)>();
            bracketRenderer.First = bracketRenderer.Second = null;
            Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
        };
        Editor.TextArea.Caret.PositionChanged += (_, _) => UpdateBracketHighlight();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainWindowViewModel old) old.SourceNavigationRequested -= NavigateToSource;
            if (e.NewValue is MainWindowViewModel current) current.SourceNavigationRequested += NavigateToSource;
        };
        Unloaded += (_, _) => updateTimer.Stop();
    }

    private void NavigateToSource(int offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > Editor.Document.TextLength) return;
        Editor.Select(offset, length);
        var line = Editor.Document.GetLineByOffset(offset);
        Editor.ScrollTo(line.LineNumber, offset - line.Offset + 1);
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || DataContext is not MainWindowViewModel vm) return;
        var redo = e.Key == Key.Y || (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        if (e.Key != Key.Z && !redo) return;
        var command = redo ? (System.Windows.Input.ICommand)vm.RedoCommand : vm.UndoCommand;
        if (command.CanExecute(null)) command.Execute(null);
        e.Handled = true;
    }

    private static void TextChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var view = (JsonSourceView)sender;
        var value = args.NewValue as string ?? string.Empty;
        if (view.Editor.Text == value) return;
        view.updatingText = true;
        try { view.Editor.Text = value; }
        finally { view.updatingText = false; }
    }

    private static void WordWrapChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) =>
        ((JsonSourceView)sender).Editor.WordWrap = (bool)args.NewValue;

    private static void IndentationSizeChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var view = (JsonSourceView)sender;
        var size = Math.Clamp((int)args.NewValue, 1, 8);
        view.indentation.IndentationSize = size;
        view.Editor.Options.IndentationSize = size;
    }

    private void UpdateStructure()
    {
        if (Editor.Document.TextLength > StructureScanLimit)
        {
            pairs = Array.Empty<(int, int)>();
            folding.UpdateFoldings(Array.Empty<NewFolding>(), -1);
            LargeDocumentMessage.Visibility = Visibility.Visible;
            UpdateBracketHighlight();
            return;
        }
        LargeDocumentMessage.Visibility = Visibility.Collapsed;
        pairs = JsonBracketScanner.FindPairs(Editor.Text);
        var document = Editor.Document;
        var sections = pairs.Where(pair => document.GetLineByOffset(pair.Open).LineNumber != document.GetLineByOffset(pair.Close).LineNumber)
            .OrderBy(pair => pair.Open).Select(pair => new NewFolding(pair.Open, pair.Close + 1));
        folding.UpdateFoldings(sections, -1);
        UpdateBracketHighlight();
    }

    private void UpdateBracketHighlight()
    {
        var offset = Editor.CaretOffset;
        bracketRenderer.First = bracketRenderer.Second = null;
        foreach (var pair in pairs)
        {
            if (pair.Open == offset || pair.Close == offset || pair.Open == offset - 1 || pair.Close == offset - 1)
            {
                bracketRenderer.First = pair.Open;
                bracketRenderer.Second = pair.Close;
                break;
            }
        }
        Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
    }

    private const string HighlightingDefinition = """
        <SyntaxDefinition name="JSON" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
          <Color name="String" foreground="DarkGreen" />
          <Color name="Number" foreground="DarkOrange" />
          <Color name="Keyword" foreground="DarkMagenta" />
          <RuleSet>
            <Span color="String"><Begin>"</Begin><End>"</End><RuleSet><Rule>\\.</Rule></RuleSet></Span>
            <Rule color="Number">(?&lt;![\w.])-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?</Rule>
            <Rule color="Keyword">\b(true|false|null)\b</Rule>
          </RuleSet>
        </SyntaxDefinition>
        """;
}
