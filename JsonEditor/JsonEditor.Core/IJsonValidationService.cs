namespace JsonEditor.Core;

public interface IJsonValidationService
{
    JsonValidationResult Validate(string sourceText);
    JsonValidationResult Validate(string sourceText, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = Validate(sourceText);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
}
