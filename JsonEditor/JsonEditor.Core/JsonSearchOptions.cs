namespace JsonEditor.Core;

[Flags]
public enum JsonSearchFields
{
    None = 0,
    PropertyNames = 1,
    StringValues = 2,
    NumericValues = 4,
    BooleanValues = 8,
    Paths = 16,
    All = PropertyNames | StringValues | NumericValues | BooleanValues | Paths
}

/// <summary>Defaults to case-insensitive partial matching across all searchable fields.</summary>
public sealed record JsonSearchOptions
{
    public JsonSearchFields Fields { get; init; } = JsonSearchFields.All;
    public bool ExactMatch { get; init; }
    public bool CaseSensitive { get; init; }
}
