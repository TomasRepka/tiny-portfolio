namespace JsonEditor.Core;

public sealed class JsonDestinationExistsException : IOException
{
    public JsonDestinationExistsException(Exception innerException) : base("The destination already exists.", innerException) { }
}
