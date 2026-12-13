namespace JsonEditor.Core;

internal sealed record JsonDocumentSnapshot(bool HasDocument, string? RootJson, string SourceText, bool IsModified,
    JsonValidationResult Validation, bool HasLastValidDocument, string? LastValidJson)
{
    public long Size => 2L * (SourceText.Length + (RootJson?.Length ?? 0) + (LastValidJson?.Length ?? 0) + (Validation.ErrorMessage?.Length ?? 0)) + 128;
}

/// <summary>Snapshot history bounded by entry count and estimated UTF-16 storage.</summary>
public sealed class JsonDocumentHistoryService : IJsonHistoryService
{
    private readonly List<JsonDocumentSnapshot> snapshots = new();
    private readonly int maxEntries;
    private readonly long maxBytes;
    private int index = -1;
    private long size;
    public JsonDocumentHistoryService(int maxEntries = 100, long maxBytes = 16 * 1024 * 1024)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEntries, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);
        this.maxEntries = maxEntries;
        this.maxBytes = maxBytes;
    }

    public bool CanUndo => index > 0;
    public bool CanRedo => index >= 0 && index < snapshots.Count - 1;
    public int Count => snapshots.Count;
    public long EstimatedBytes => size;

    public void Reset(JsonDocumentState document)
    {
        ArgumentNullException.ThrowIfNull(document);
        snapshots.Clear(); size = 0; index = -1;
        if (2L * document.SourceText.Length + 128 <= maxBytes) Add(document.CaptureSnapshot());
    }

    public void Record(JsonDocumentState document, bool coalesceWithPrevious = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (2L * document.SourceText.Length + 128 > maxBytes)
        {
            snapshots.Clear(); size = 0; index = -1;
            return;
        }
        var snapshot = document.CaptureSnapshot();
        if (index >= 0 && snapshots[index] == snapshot) return;
        var hadRedo = CanRedo;
        while (snapshots.Count > index + 1) RemoveAt(snapshots.Count - 1);
        if (coalesceWithPrevious && !hadRedo && index > 0) RemoveAt(index);
        Add(snapshot);
    }

    public void Undo(JsonDocumentState document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!CanUndo) throw new InvalidOperationException("Nothing to undo.");
        document.RestoreSnapshot(snapshots[index - 1]);
        index--;
    }

    public void Redo(JsonDocumentState document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!CanRedo) throw new InvalidOperationException("Nothing to redo.");
        document.RestoreSnapshot(snapshots[index + 1]);
        index++;
    }

    private void Add(JsonDocumentSnapshot snapshot)
    {
        if (snapshot.Size > maxBytes) { snapshots.Clear(); size = 0; index = -1; return; }
        snapshots.Add(snapshot); size += snapshot.Size; index = snapshots.Count - 1;
        while (snapshots.Count > maxEntries || size > maxBytes) RemoveAt(0);
    }

    private void RemoveAt(int position)
    {
        size -= snapshots[position].Size;
        snapshots.RemoveAt(position);
        if (position <= index) index--;
    }
}
