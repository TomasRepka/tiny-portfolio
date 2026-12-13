using CommunityToolkit.Mvvm.Input;
using JsonEditor.Core;

namespace JsonEditor.Desktop;

public partial class MainWindowViewModel
{
    private IJsonHistoryService history = new JsonDocumentHistoryService();
    private bool sourceHistoryGroup;
    private bool coalesceSource;
    private DateTimeOffset lastSourceInput;

    private void ResetHistory()
    {
        history = new JsonDocumentHistoryService();
        EndSourceHistoryGroup();
        if (document is not null) history.Reset(document);
        RefreshHistoryCommands();
    }

    private void NoteSourceInput()
    {
        var now = DateTimeOffset.UtcNow;
        coalesceSource = sourceHistoryGroup && now - lastSourceInput <= TimeSpan.FromSeconds(1);
        lastSourceInput = now;
        RefreshHistoryCommands();
    }

    private void EndSourceHistoryGroup() { sourceHistoryGroup = false; coalesceSource = false; }
    private void RecordSourceHistory()
    {
        RecordHistory(coalesceSource);
        sourceHistoryGroup = true;
    }
    private void RecordHistory(bool coalesce)
    {
        if (document is not null) history.Record(document, coalesce);
        RefreshHistoryCommands();
    }
    private void RefreshHistoryCommands()
    {
        UndoCommand.NotifyCanExecuteChanged(); RedoCommand.NotifyCanExecuteChanged();
    }
    private bool CanUndoHistory() => !isBusy && document is not null && (history.CanUndo || IsSourceValidationPending);
    private bool CanRedoHistory() => !isBusy && !IsSourceValidationPending && !HasUnsynchronizedSource && document is not null && history.CanRedo;

    [RelayCommand(CanExecute = nameof(CanUndoHistory))]
    private async Task UndoAsync()
    {
        SetBusy(true);
        try
        {
            await SourceSynchronizationTask;
            if (document is not null && history.CanUndo)
            {
                EndSourceHistoryGroup();
                history.Undo(document);
                UpdateSourceFromDocument();
                RefreshDocument();
            }
        }
        catch (Exception) { dialogs.ShowError("Undo could not be completed. Review the document and try again."); }
        finally { SetBusy(false); }
    }

    [RelayCommand(CanExecute = nameof(CanRedoHistory))]
    private void Redo()
    {
        try
        {
            if (document is null) return;
            EndSourceHistoryGroup();
            history.Redo(document);
            UpdateSourceFromDocument();
            RefreshDocument();
        }
        catch (Exception) { dialogs.ShowError("Redo could not be completed. Review the document and try again."); }
        finally { RefreshHistoryCommands(); }
    }
}
