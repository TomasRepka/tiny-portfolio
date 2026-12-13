using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace JsonEditor.Desktop;

internal sealed class JsonBracketRenderer : IBackgroundRenderer
{
    private readonly Brush fill = new SolidColorBrush(Color.FromArgb(70, 50, 130, 220));
    private readonly Pen outline = new(Brushes.SteelBlue, 1);
    public int? First { get; set; }
    public int? Second { get; set; }
    public KnownLayer Layer => KnownLayer.Selection;

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (!textView.VisualLinesValid) return;
        foreach (var offset in new[] { First, Second })
        {
            if (offset is not int position) continue;
            foreach (var rectangle in BackgroundGeometryBuilder.GetRectsForSegment(textView, new TextSegment { StartOffset = position, Length = 1 }))
                drawingContext.DrawRectangle(fill, outline, rectangle);
        }
    }
}
