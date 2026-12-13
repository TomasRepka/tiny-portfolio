using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using JsonEditor.Core;

namespace JsonEditor.Desktop;

/// <summary>Presentation state for one lazily generated JSON tree node.</summary>
public sealed class JsonTreeItemViewModel : ObservableObject
{
    private readonly Lazy<LazyItems> children;
    private readonly Action<JsonTreeItemViewModel, bool> expansionChanged;
    private bool isExpanded;
    private bool isSelected;

    internal JsonTreeItemViewModel(JsonTreeNode node, Action<JsonTreeItemViewModel, bool> expansionChanged)
    {
        Node = node;
        this.expansionChanged = expansionChanged;
        children = new Lazy<LazyItems>(() => new LazyItems(node.Children, expansionChanged));
    }

    public JsonTreeNode Node { get; }
    public IReadOnlyList<JsonTreeItemViewModel> Children => children.Value;
    internal IEnumerable<JsonTreeItemViewModel> CreatedChildren => children.IsValueCreated ? children.Value.Created : Array.Empty<JsonTreeItemViewModel>();
    public string Name => Node.Name ?? (Node.ArrayIndex is int index ? $"[{index}]" : "$");
    public string DisplayValue => Node.DisplayValue;
    public string TypeLabel => Node.DataType switch
    {
        JsonValueKind.Object => "Object",
        JsonValueKind.Array => "Array",
        JsonValueKind.String => "String",
        JsonValueKind.Number => "Number",
        JsonValueKind.True or JsonValueKind.False => "Boolean",
        _ => "Null"
    };
    public bool IsContainer => Node.DataType is JsonValueKind.Object or JsonValueKind.Array;
    public bool IsExpanded
    {
        get => isExpanded;
        set { if (SetProperty(ref isExpanded, value)) expansionChanged(this, value); }
    }
    public bool IsSelected { get => isSelected; set => SetProperty(ref isSelected, value); }

    // IList lets WPF's virtualizing panel request only the visible children.
    private sealed class LazyItems : IReadOnlyList<JsonTreeItemViewModel>, System.Collections.IList
    {
        private readonly IReadOnlyList<JsonTreeNode> source;
        private readonly Action<JsonTreeItemViewModel, bool> changed;
        private readonly JsonTreeItemViewModel?[] cache;
        public LazyItems(IReadOnlyList<JsonTreeNode> source, Action<JsonTreeItemViewModel, bool> changed)
        {
            this.source = source; this.changed = changed; cache = new JsonTreeItemViewModel?[source.Count];
        }
        public int Count => cache.Length;
        public JsonTreeItemViewModel this[int index] => cache[index] ??= new JsonTreeItemViewModel(source[index], changed);
        public IEnumerable<JsonTreeItemViewModel> Created => cache.OfType<JsonTreeItemViewModel>();
        public IEnumerator<JsonTreeItemViewModel> GetEnumerator() { for (var i = 0; i < Count; i++) yield return this[i]; }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        object? System.Collections.IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
        bool System.Collections.IList.IsReadOnly => true;
        bool System.Collections.IList.IsFixedSize => true;
        bool System.Collections.ICollection.IsSynchronized => false;
        object System.Collections.ICollection.SyncRoot => this;
        int System.Collections.IList.Add(object? value) => throw new NotSupportedException();
        void System.Collections.IList.Clear() => throw new NotSupportedException();
        void System.Collections.IList.Insert(int index, object? value) => throw new NotSupportedException();
        void System.Collections.IList.Remove(object? value) => throw new NotSupportedException();
        void System.Collections.IList.RemoveAt(int index) => throw new NotSupportedException();
        bool System.Collections.IList.Contains(object? value) => ((System.Collections.IList)this).IndexOf(value) >= 0;
        int System.Collections.IList.IndexOf(object? value)
        {
            for (var i = 0; i < Count; i++) if (ReferenceEquals(cache[i], value) && value is not null) return i;
            return -1;
        }
        void System.Collections.ICollection.CopyTo(Array array, int index)
        {
            for (var i = 0; i < Count; i++) array.SetValue(this[i], index + i);
        }
    }
}
