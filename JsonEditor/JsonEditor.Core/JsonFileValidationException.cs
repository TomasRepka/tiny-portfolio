namespace JsonEditor.Core;

/// <summary>Reports why a file's JSON source could not be loaded.</summary>
public sealed class JsonFileValidationException : Exception
{
    public JsonFileValidationException(JsonValidationResult validation)
        : base(validation.ErrorMessage ?? "Invalid JSON.") => Validation = validation;

    public JsonValidationResult Validation { get; }
}
