namespace ImageCompare.Services;

public interface IUserDialogService
{
    string? SelectImageFile(string title);
    string? SelectExportFile();
    void ShowError(string message);
}
