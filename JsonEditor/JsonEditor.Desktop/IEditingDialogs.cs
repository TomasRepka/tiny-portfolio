namespace JsonEditor.Desktop;

public interface IEditingDialogs
{
    string? Prompt(string title, string label, string initialValue);
    bool Confirm(string message);
}
