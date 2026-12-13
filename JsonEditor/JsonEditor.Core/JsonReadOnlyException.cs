namespace JsonEditor.Core;

public sealed class JsonReadOnlyException : UnauthorizedAccessException
{
    public JsonReadOnlyException() : base("The destination file is read-only.") { }
}
