namespace JsonEditor.Core;

/// <summary>The destination changed or disappeared since it was opened.</summary>
public sealed class JsonFileConflictException : IOException
{
    public JsonFileConflictException(Exception? innerException = null)
        : base("The file changed or was removed outside the editor.", innerException) { }
}
