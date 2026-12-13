using System.Text.Json;
using System.Text.Json.Nodes;
using JsonEditor.Core;

namespace JsonEditor.Desktop;

public partial class MainWindowViewModel
{
    private CancellationTokenSource? sourceValidationCancellation;
    private long sourceValidationGeneration;
    private long documentRevision;
    private bool updatingSourceBuffer;
    private bool isSourceValidationPending;
    private string? validationNotice;
    public event EventHandler? WorkspaceFocusRequested;
    public Task SourceSynchronizationTask { get; private set; } = Task.CompletedTask;
    public bool IsSourceValidationPending => isSourceValidationPending;
    public string ValidationError
    {
        get
        {
            if (document?.Validation is not { Status: JsonValidationStatus.Invalid } error) return string.Empty;
            return UserErrorMessages.Validation(error);
        }
    }

    private void ClearValidationNotice()
    {
        validationNotice = null;
        OnPropertyChanged(nameof(Status));
    }

    private bool CanValidate() => !isBusy && document is not null;

    [CommunityToolkit.Mvvm.Input.RelayCommand(CanExecute = nameof(CanValidate))]
    private async Task ValidateAsync()
    {
        var state = document;
        if (state is null) return;
        SetBusy(true);
        try
        {
            await SourceSynchronizationTask;
            if (!ReferenceEquals(document, state) || state.SourceText != SourceBuffer || IsSourceValidationPending)
                validationNotice = "The source changed; validate again.";
            else
            {
                var source = SourceBuffer;
                var result = await Task.Run(() => validationService.Validate(source));
                if (!ReferenceEquals(document, state) || SourceBuffer != source)
                    validationNotice = "The source changed; validate again.";
                else if (result.Status == JsonValidationStatus.Valid)
                    validationNotice = "JSON is valid.";
                else
                {
                    validationNotice = UserErrorMessages.Validation(result);
                    if (!IsSourceVisible) ViewMode = EditorViewMode.Split;
                }
            }
        }
        catch (Exception) { validationNotice = "Validation could not be completed."; }
        finally { SetBusy(false); }
    }

    private void SetSourcePending(bool pending)
    {
        isSourceValidationPending = pending;
        OnPropertyChanged(nameof(IsSourceValidationPending));
        RefreshEditingCommands();
        RefreshHistoryCommands();
        ScheduleSearch();
    }

    private void UpdateSourceFromDocument()
    {
        var source = document?.SourceText ?? string.Empty;
        sourceBufferBaseline = source;
        updatingSourceBuffer = true;
        try { SourceBuffer = source; }
        finally { updatingSourceBuffer = false; }
        OnPropertyChanged(nameof(HasUnsynchronizedSource));
    }

    private void CancelSourceValidation()
    {
        sourceValidationGeneration++;
        sourceValidationCancellation?.Cancel();
        sourceValidationCancellation?.Dispose();
        sourceValidationCancellation = null;
        SourceSynchronizationTask = Task.CompletedTask;
        SetSourcePending(false);
    }

    private void ScheduleSourceValidation()
    {
        CancelSourceValidation();
        var cancellation = new CancellationTokenSource();
        sourceValidationCancellation = cancellation;
        var token = cancellation.Token;
        var generation = sourceValidationGeneration;
        var state = document!;
        var text = SourceBuffer;
        SetSourcePending(true);
        SourceSynchronizationTask = SynchronizeSourceAsync(state, text, generation, documentRevision, token);
    }

    private async Task SynchronizeSourceAsync(JsonDocumentState state, string text, long generation, long revision, CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(400), token);
            var result = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var validation = validationService.Validate(text, token);
                if (validation.Status != JsonValidationStatus.Valid) return (validation, (JsonNode?)null);
                try
                {
                    var root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = JsonValidationService.MaximumNestingDepth });
                    token.ThrowIfCancellationRequested();
                    return (validation, root);
                }
                catch (JsonException exception)
                {
                    return (new JsonValidationResult(JsonValidationStatus.Invalid, "Malformed JSON.", exception.LineNumber, exception.BytePositionInLine, JsonValidationErrorCode.MalformedJson), (JsonNode?)null);
                }
            }, token);
            if (token.IsCancellationRequested || generation != sourceValidationGeneration || revision != documentRevision || !ReferenceEquals(document, state) || SourceBuffer != text) return;
            if (result.Item1.Status == JsonValidationStatus.Valid)
            {
                sourceBufferBaseline = text;
                state.SetValidDocument(result.Item2, text, isModified: true);
                OnPropertyChanged(nameof(HasUnsynchronizedSource));
                RecordSourceHistory();
            }
            else
            {
                var error = result.Item1.Status == JsonValidationStatus.Invalid ? result.Item1 : new JsonValidationResult(JsonValidationStatus.Invalid, "JSON validation did not complete.");
                state.SetInvalidSource(text, error);
                RecordSourceHistory();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (generation == sourceValidationGeneration && revision == documentRevision && ReferenceEquals(document, state) && SourceBuffer == text)
            {
                state.SetInvalidSource(text, new JsonValidationResult(JsonValidationStatus.Invalid, "JSON validation failed."));
                RecordSourceHistory();
            }
        }
        finally
        {
            if (generation == sourceValidationGeneration) SetSourcePending(false);
        }
    }
}
