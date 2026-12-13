namespace JsonEditor.Core;

public enum JsonValidationStatus { NotValidated, Valid, Invalid }
public enum JsonValidationErrorCode { None, MalformedJson, DuplicateProperty, MaximumDepth, InvalidUnicode }

/// <summary>Validation status and optional zero-based source diagnostics.</summary>
public sealed record JsonValidationResult(JsonValidationStatus Status, string? ErrorMessage = null, long? LineNumber = null, long? BytePositionInLine = null, JsonValidationErrorCode ErrorCode = JsonValidationErrorCode.None)
{
    public static JsonValidationResult NotValidated { get; } = new(JsonValidationStatus.NotValidated);
    public static JsonValidationResult Valid { get; } = new(JsonValidationStatus.Valid);
}
