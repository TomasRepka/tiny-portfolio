namespace JsonEditor.Desktop;

public enum UnsavedChoice { Save, Discard, Cancel }

public interface IFileDialogs
{
    string? OpenFile();
    string? SaveFile(string? currentPath);
    UnsavedChoice ConfirmUnsavedChanges();
    void ShowError(string message);
}
