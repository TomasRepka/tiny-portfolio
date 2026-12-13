using System.Windows.Controls;

namespace JsonEditor.Desktop;

/// <summary>Allows a search result to be realized without turning virtualization off.</summary>
public sealed class NavigableVirtualizingStackPanel : VirtualizingStackPanel
{
    public void RealizeIndex(int index) => BringIndexIntoView(index);
}
