using QrLicenseGenerator.Models;
using System.Windows.Forms;

namespace QrLicenseGenerator.Services;

public sealed class FileSaveService : IFileSaveService
{
    private readonly Func<Form?> mainFormProvider;

    public FileSaveService(Func<Form?> mainFormProvider)
    {
        this.mainFormProvider = mainFormProvider;
    }

    public async Task<FileSaveResult> SavePngAsync(
        byte[] pngBytes,
        string suggestedFilename,
        CancellationToken cancellationToken = default)
    {
        if (pngBytes.Length == 0)
        {
            return new FileSaveResult { ErrorMessage = "There is no generated image to save." };
        }

        try
        {
            using var dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = ".png",
                FileName = suggestedFilename,
                Filter = "PNG image (*.png)|*.png",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                OverwritePrompt = true,
                Title = "Save PNG"
            };

            if (ShowDialogOnUiThread(dialog) != DialogResult.OK)
            {
                return new FileSaveResult { Canceled = true };
            }

            await File.WriteAllBytesAsync(dialog.FileName, pngBytes, cancellationToken);
            return new FileSaveResult { Saved = true, FilePath = dialog.FileName };
        }
        catch (OperationCanceledException)
        {
            return new FileSaveResult { Canceled = true };
        }
        catch (Exception ex)
        {
            return new FileSaveResult
            {
                ErrorMessage = $"The PNG could not be saved. {ex.Message}"
            };
        }
    }

    private DialogResult ShowDialogOnUiThread(SaveFileDialog dialog)
    {
        var mainForm = mainFormProvider();
        if (mainForm is null || mainForm.IsDisposed || !mainForm.IsHandleCreated)
        {
            return dialog.ShowDialog();
        }

        if (!mainForm.InvokeRequired)
        {
            return dialog.ShowDialog(mainForm);
        }

        return (DialogResult)mainForm.Invoke(
            new Func<DialogResult>(() => dialog.ShowDialog(mainForm)));
    }
}
