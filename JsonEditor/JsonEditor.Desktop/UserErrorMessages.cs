using System.IO;
using System.Security;
using System.Text.Json;
using JsonEditor.Core;

namespace JsonEditor.Desktop;

/// <summary>Maps errors to safe UI messages without exposing document contents or exception details.</summary>
public static class UserErrorMessages
{
    public static string Validation(JsonValidationResult result)
    {
        var message = result.ErrorCode switch
        {
            JsonValidationErrorCode.DuplicateProperty => "Duplicate property names are not supported.",
            JsonValidationErrorCode.MaximumDepth => $"JSON nesting exceeds the limit of {JsonValidationService.MaximumNestingDepth} levels.",
            JsonValidationErrorCode.InvalidUnicode => "The JSON contains invalid Unicode.",
            _ => "The JSON is malformed."
        };
        return result.LineNumber is long line && result.BytePositionInLine is long position
            ? $"Line {line + 1}, byte {position + 1}: {message}" : message;
    }

    public static string Open(Exception exception) => exception switch
    {
        JsonFileValidationException validation => Validation(validation.Validation),
        InvalidDataException => "This file is not valid UTF-8 JSON.",
        FileNotFoundException or DirectoryNotFoundException => "The file could not be found.",
        UnauthorizedAccessException or SecurityException => "Access to the file was denied.",
        JsonException => "The file contains malformed JSON.",
        IOException => "The file could not be read. Check whether it is in use and try again.",
        _ => "The file could not be opened. Check the file and try again."
    };

    public static string Save(Exception exception) => exception switch
    {
        JsonFileValidationException validation => Validation(validation.Validation),
        JsonFileConflictException => "The file changed or was removed outside the editor. Reopen it or save a copy.",
        JsonReadOnlyException => "The file is read-only. Save a copy or change its permissions.",
        JsonDestinationExistsException => "That file already exists. Choose a different name.",
        UnauthorizedAccessException or SecurityException => "Access was denied. Check the destination permissions or save a copy.",
        FileNotFoundException or DirectoryNotFoundException => "The destination folder could not be found.",
        InvalidOperationException => "The document could not be saved. Try again or save a copy.",
        IOException => "The file could not be saved. Check the destination and try again.",
        _ => "The document could not be saved. Try again or save a copy."
    };

    public static string Edit(Exception exception) => exception switch
    {
        ArgumentException argument when argument.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase) => "A property with that name already exists.",
        ArgumentException => "The edit could not be applied. Check the value or property name.",
        InvalidOperationException => "The selection is out of date or the document is invalid. Try again.",
        _ => "The edit could not be applied. Review the document and try again."
    };
}
