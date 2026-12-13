using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JsonEditor.Core;

namespace JsonEditor.Desktop;

public partial class MainWindowViewModel
{
    private readonly JsonSearchService searchService = new();
    private CancellationTokenSource? searchCancellation;
    private long searchGeneration;
    private CancellationTokenSource? sourceNavigationCancellation;
    private IReadOnlyList<JsonSearchResult> searchResults = Array.Empty<JsonSearchResult>();
    private int searchIndex = -1;

    [ObservableProperty] private bool isSearchVisible;
    [ObservableProperty] private string searchQuery = string.Empty;
    [ObservableProperty] private bool searchExact;
    [ObservableProperty] private bool searchCaseSensitive;
    [ObservableProperty] private bool searchNames = true;
    [ObservableProperty] private bool searchValues = true;
    [ObservableProperty] private bool searchPaths = true;
    public event EventHandler? SearchFocusRequested;
    public event EventHandler? SearchClosed;
    public event Action<string>? TreeNavigationRequested;
    public event Action<int, int>? SourceNavigationRequested;
    public Task SearchTask { get; private set; } = Task.CompletedTask;
    public Task SourceNavigationTask { get; private set; } = Task.CompletedTask;
    public int MatchCount => searchResults.Count;
    public string MatchCountText => searchResults.Count == 0 ? "0 / 0" : $"{searchIndex + 1} / {searchResults.Count}";
    public IReadOnlyList<JsonSearchResult> SearchResults => searchResults;

    partial void OnSearchQueryChanged(string value) => ScheduleSearch();
    partial void OnSearchExactChanged(bool value) => ScheduleSearch();
    partial void OnSearchCaseSensitiveChanged(bool value) => ScheduleSearch();
    partial void OnSearchNamesChanged(bool value) => ScheduleSearch();
    partial void OnSearchValuesChanged(bool value) => ScheduleSearch();
    partial void OnSearchPathsChanged(bool value) => ScheduleSearch();
    partial void OnIsSearchVisibleChanged(bool value) => CloseSearchCommand.NotifyCanExecuteChanged();

    [RelayCommand]
    private void ShowSearch() { IsSearchVisible = true; SearchFocusRequested?.Invoke(this, EventArgs.Empty); }
    [RelayCommand(CanExecute = nameof(IsSearchVisible))]
    private void CloseSearch() { IsSearchVisible = false; SearchQuery = string.Empty; ClearResults(); SearchClosed?.Invoke(this, EventArgs.Empty); }
    [RelayCommand]
    private void ClearSearch() { SearchQuery = string.Empty; ClearResults(); SearchFocusRequested?.Invoke(this, EventArgs.Empty); }
    private bool HasMatches() => searchResults.Count > 0;
    [RelayCommand(CanExecute = nameof(HasMatches))]
    private void NextMatch() => NavigateMatch((searchIndex + 1) % searchResults.Count);
    [RelayCommand(CanExecute = nameof(HasMatches))]
    private void PreviousMatch() => NavigateMatch((searchIndex + searchResults.Count - 1) % searchResults.Count);

    private void ClearResults()
    {
        sourceNavigationCancellation?.Cancel();
        sourceNavigationCancellation?.Dispose();
        sourceNavigationCancellation = null;
        searchResults = Array.Empty<JsonSearchResult>(); searchIndex = -1;
        OnPropertyChanged(nameof(MatchCount)); OnPropertyChanged(nameof(MatchCountText)); OnPropertyChanged(nameof(SearchResults));
        NextMatchCommand.NotifyCanExecuteChanged(); PreviousMatchCommand.NotifyCanExecuteChanged();
    }

    private void ScheduleSearch()
    {
        searchGeneration++;
        searchCancellation?.Cancel();
        searchCancellation?.Dispose();
        searchCancellation = null;
        SearchTask = Task.CompletedTask;
        ClearResults();
        if (document?.HasDocument != true || document.Validation.Status != JsonValidationStatus.Valid ||
            IsSourceValidationPending || HasUnsynchronizedSource || string.IsNullOrEmpty(SearchQuery)) return;
        var fields = JsonSearchFields.None;
        if (SearchNames) fields |= JsonSearchFields.PropertyNames;
        if (SearchValues) fields |= JsonSearchFields.StringValues | JsonSearchFields.NumericValues | JsonSearchFields.BooleanValues;
        if (SearchPaths) fields |= JsonSearchFields.Paths;
        if (fields == JsonSearchFields.None) return;
        var options = new JsonSearchOptions { Fields = fields, ExactMatch = SearchExact, CaseSensitive = SearchCaseSensitive };
        var cancellation = new CancellationTokenSource();
        searchCancellation = cancellation;
        SearchTask = RunSearchAsync(document, document.SourceText, documentRevision, SearchQuery, options, searchGeneration, cancellation.Token);
    }

    private async Task RunSearchAsync(JsonDocumentState state, string source, long revision, string query, JsonSearchOptions options, long generation, CancellationToken token)
    {
        try
        {
            await Task.Delay(300, token);
            var results = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var root = JsonNode.Parse(source, documentOptions: new JsonDocumentOptions { MaxDepth = JsonValidationService.MaximumNestingDepth });
                token.ThrowIfCancellationRequested();
                return searchService.Search(new JsonTreeService().BuildTree(root), query, options, token);
            }, token);
            if (token.IsCancellationRequested || generation != searchGeneration || revision != documentRevision || !ReferenceEquals(document, state)) return;
            searchResults = results;
            searchIndex = results.Count == 0 ? -1 : 0;
            OnPropertyChanged(nameof(MatchCount)); OnPropertyChanged(nameof(MatchCountText)); OnPropertyChanged(nameof(SearchResults));
            NextMatchCommand.NotifyCanExecuteChanged(); PreviousMatchCommand.NotifyCanExecuteChanged();
            if (searchIndex >= 0) { NavigateMatch(searchIndex); await SourceNavigationTask; }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (JsonException) { if (generation == searchGeneration) ClearResults(); }
    }

    private void NavigateMatch(int index)
    {
        if (index < 0 || index >= searchResults.Count || IsSourceValidationPending || HasUnsynchronizedSource) return;
        var result = searchResults[index];
        var target = FindItem(result.JsonPointer);
        if (target is null) return;
        for (var parent = target.Node.Parent; parent is not null; parent = parent.Parent)
            if (FindItem(parent.JsonPointer) is { } ancestor) ancestor.IsExpanded = true;
        searchIndex = index;
        OnPropertyChanged(nameof(MatchCountText));
        if (selectedTreeItem is not null && !ReferenceEquals(selectedTreeItem, target)) selectedTreeItem.IsSelected = false;
        target.IsSelected = true;
        SelectTreeItem(target);
        TreeNavigationRequested?.Invoke(result.JsonPointer);
        sourceNavigationCancellation?.Cancel();
        sourceNavigationCancellation?.Dispose();
        sourceNavigationCancellation = null;
        SourceNavigationTask = Task.CompletedTask;
        if (document is not null && document.SourceText == SourceBuffer)
        {
            var cancellation = new CancellationTokenSource();
            sourceNavigationCancellation = cancellation;
            SourceNavigationTask = LocateSourceAsync(SourceBuffer, result, searchGeneration, cancellation.Token);
        }
    }

    private async Task LocateSourceAsync(string source, JsonSearchResult result, long generation, CancellationToken token)
    {
        try
        {
            var match = await Task.Run(() =>
            {
                var found = JsonSourceLocator.TryLocate(source, result.JsonPointer,
                    (result.MatchedFields & JsonSearchFields.PropertyNames) != 0, out var offset, out var length, token);
                return (found, offset, length);
            }, token);
            if (match.found && !token.IsCancellationRequested && generation == searchGeneration && SourceBuffer == source &&
                selectedTreeItem?.Node.JsonPointer == result.JsonPointer)
                SourceNavigationRequested?.Invoke(match.offset, match.length);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}
