using System.Text.Json;

namespace JsonEditor.Core;

/// <summary>Searches property names, primitive values, and JSON paths without changing the model.</summary>
public sealed class JsonSearchService : IJsonSearchService
{
    public IReadOnlyList<JsonSearchResult> Search(JsonTreeNode root, string query, JsonSearchOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        options ??= new JsonSearchOptions();
        if ((options.Fields & ~JsonSearchFields.All) != 0) throw new ArgumentOutOfRangeException(nameof(options), "Unknown search field.");
        // An empty substring otherwise matches every field. Exact empty searches remain useful.
        if (query.Length == 0 && !options.ExactMatch) return Array.Empty<JsonSearchResult>();

        var comparison = options.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var matches = new List<JsonSearchResult>();
        var pending = new Stack<IEnumerator<JsonTreeNode>>();
        JsonTreeNode? node = root;
        try
        {
          while (node is not null)
          {
            cancellationToken.ThrowIfCancellationRequested();
            var fields = JsonSearchFields.None;
            string? firstMatch = null;
            void Match(JsonSearchFields field, string? value)
            {
                if ((options.Fields & field) == 0 || value is null) return;
                var matched = options.ExactMatch ? string.Equals(value, query, comparison) : value.Contains(query, comparison);
                if (!matched) return;
                fields |= field;
                firstMatch ??= value;
            }

            Match(JsonSearchFields.PropertyNames, node.Name);
            switch (node.DataType)
            {
                case JsonValueKind.String: Match(JsonSearchFields.StringValues, node.DisplayValue); break;
                case JsonValueKind.Number: Match(JsonSearchFields.NumericValues, node.DisplayValue); break;
                case JsonValueKind.True:
                case JsonValueKind.False: Match(JsonSearchFields.BooleanValues, node.DisplayValue); break;
            }
            Match(JsonSearchFields.Paths, node.Path);
            if (fields != JsonSearchFields.None) matches.Add(new JsonSearchResult(node, firstMatch!, fields));

            pending.Push(node.EnumerateChildrenUncached().GetEnumerator());
            node = null;
            while (pending.TryPeek(out var iterator))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (iterator.MoveNext()) { node = iterator.Current; break; }
                pending.Pop().Dispose();
            }
          }
        }
        finally { while (pending.TryPop(out var iterator)) iterator.Dispose(); }
        return matches.AsReadOnly();
    }
}
