using System.Windows;

namespace JsonEditor.Desktop;

public sealed class WindowsClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text);
        Clipboard.SetDataObject(data, true);
    }
}
