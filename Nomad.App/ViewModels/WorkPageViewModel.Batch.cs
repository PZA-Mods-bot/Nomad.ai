using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nomad.Core.Git;

namespace Nomad.App.ViewModels;

public sealed partial class WorkPageViewModel
{
    #region Issue selection

    /// <summary>
    /// Selection survives reordering and replacement of repository cards during a refresh.
    /// </summary>
    private readonly HashSet<string> _checked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The one checkout that will receive this session.
    /// </summary>
    private string _repository = "";

    /// <summary>
    /// The harness and model selectors on both the page and the batch editor.
    /// </summary>
    public WorkAgentsViewModel Agents { get; }

    /// <summary>
    /// Whether the header offers actions for manually checked issues.
    /// </summary>
    public bool HasSelection => _checked.Count > 0;

    /// <summary>
    /// Scope of the pending session.
    /// </summary>
    public string SelectionText => _checked.Count switch
    {
        0 => _repository,
        1 => $"1 issue selected  ·  {_repository}",
        _ => $"{_checked.Count} issues selected  ·  {_repository}"
    };

    /// <summary>
    /// A preview of the links that will be included in the prompt.
    /// </summary>
    public string IssueNumbers => HasSelection
        ? string.Join("   ", SelectedRows().OrderBy(r => r.Item.Number).Select(r => r.NumberText))
        : BugPreview;

    /// <summary>
    /// The repository matching the selection, even after a refresh rebuilt its card.
    /// </summary>
    private WorkGroupViewModel? Project => Groups.FirstOrDefault(g => g.NameWithOwner.Equals(_repository, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Resolve by URL at launch so closed issues cannot slip into the batch during the removal animation.
    /// </summary>
    private IEnumerable<WorkRowViewModel> SelectedRows() =>
        Project?.Issues.Where(r => !r.IsLeaving && _checked.Contains(r.Url)) ?? [];

    /// <summary>
    /// Check or uncheck an issue. A batch operates in one repository.
    /// </summary>
    [RelayCommand]
    private void ToggleIssue(WorkRowViewModel row)
    {
        if (!row.IsIssue || row.IsLeaving) return;

        var group = Groups.FirstOrDefault(g => g.Issues.Contains(row));
        if (group is null || !SelectProject(group)) return;

        if (!_checked.Remove(row.Url)) _checked.Add(row.Url);

        RestoreChecks();
        NotifySelection();
    }

    /// <summary>
    /// Select all currently unassigned bug issues in this checkout, keeping individual choices.
    /// </summary>
    [RelayCommand]
    private void SelectBugs(WorkGroupViewModel group)
    {
        if (!SelectProject(group)) return;

        _checked.UnionWith(group.Issues.Where(r => r.IsUnassignedBug).Select(r => r.Url));
        RestoreChecks();
        NotifySelection();
    }

    /// <summary>
    /// Load the saved prompt once per selection and keep the editor scoped to a single checkout.
    /// </summary>
    private bool SelectProject(WorkGroupViewModel group)
    {
        if (HasSelection && group != Project)
        {
            BatchMessage = "Clear the current selection before switching repositories.";
            return false;
        }

        if (!HasSelection)
        {
            _repository = group.NameWithOwner;
            LoadPreset();
        }

        BatchMessage = "";
        return true;
    }

    /// <summary>
    /// Show the selection on newly created rows.
    /// </summary>
    private void RestoreChecks()
    {
        foreach (var group in Groups)
        {
            foreach (var row in group.Issues) row.IsChecked = !row.IsLeaving && _checked.Contains(row.Url);
            group.JoinSelection();
        }
    }

    /// <summary>
    /// Only prune after every repository lookup has finished.
    /// </summary>
    private void SyncSelection()
    {
        if (!HasSelection) return;

        _checked.IntersectWith(SelectedRows().Select(r => r.Url).ToArray());
        NotifySelection();
    }

    /// <summary>
    /// Clear the selection and close the editor after launching or cancelling.
    /// </summary>
    [RelayCommand]
    private void ClearSelection()
    {
        _checked.Clear();
        RestoreChecks();
        NotifySelection();
    }

    /// <summary>
    /// Keep the action bar and issue preview aligned with the selected URLs.
    /// </summary>
    private void NotifySelection()
    {
        if (!HasSelection)
        {
            EditingBatch = false;
            BatchMessage = "";
        }

        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(IssueNumbers));
    }

    #endregion

    #region Automatic selection

    /// <summary>
    /// Cancel obsolete previews when typing, changing direction or leaving the editor.
    /// </summary>
    private CancellationTokenSource? _lookup;

    /// <summary>
    /// Snapshot in creation order, including issues outside the dashboard's first page.
    /// </summary>
    private List<WorkItem> _bugs = [];

    /// <summary>
    /// Direction of the GitHub creation date query.
    /// </summary>
    public string[] BugOrders { get; } = ["Oldest first", "Newest first"];

    /// <summary>
    /// Index into the order choices.
    /// </summary>
    [ObservableProperty]
    public partial int BugOrder { get; set; }

    /// <summary>
    /// Maximum number of issues, independent of the worker limit.
    /// </summary>
    [ObservableProperty]
    public partial string BugCount { get; set; } = "10";

    /// <summary>
    /// Matching numbers or the reason no automatic session is ready.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IssueNumbers), nameof(ReadyToLaunch))]
    public partial string BugPreview { get; private set; } = "";

    /// <summary>
    /// Automatic sessions launch only after resolving a nonempty preview.
    /// </summary>
    public bool ReadyToLaunch => HasSelection || _bugs.Count > 0;

    /// <summary>
    /// Open the repository's editor even without checked rows.
    /// </summary>
    [RelayCommand]
    private void ConfigureIssues(WorkGroupViewModel group)
    {
        if (!SelectProject(group)) return;

        OnPropertyChanged(nameof(SelectionText));
        ToggleEditor();
    }

    /// <summary>
    /// Refresh the preview when the requested size changes.
    /// </summary>
    partial void OnBugCountChanged(string value) => RefreshBugs();

    /// <summary>
    /// Refresh the preview when the requested order changes.
    /// </summary>
    partial void OnBugOrderChanged(int value) => RefreshBugs();

    /// <summary>
    /// Discard pending requests on dismissal and fetch a fresh snapshot on entry.
    /// </summary>
    partial void OnEditingBatchChanged(bool value) => RefreshBugs();

    /// <summary>
    /// Clear stale candidates immediately so a click cannot start a session with the previous selection.
    /// </summary>
    private void RefreshBugs()
    {
        _lookup?.Cancel();
        _lookup?.Dispose();
        _lookup = null;
        _bugs = [];
        OnPropertyChanged(nameof(ReadyToLaunch));
        if (HasSelection || !EditingBatch || Project is not { } project) return;

        if (!int.TryParse(BugCount, out var count) || count < 1)
        {
            BugPreview = "Enter a positive whole number.";
            return;
        }

        BugPreview = "Finding unassigned bugs…";
        _lookup = new();
        _ = PreviewBugsAsync(project, count, BugOrder == 1, _lookup.Token);
    }

    /// <summary>
    /// Debounce typing and publish only the current request, even if an earlier gh process finishes later.
    /// </summary>
    private async Task PreviewBugsAsync(WorkGroupViewModel project, int count, bool newest, CancellationToken token)
    {
        try
        {
            await Task.Delay(220, token);
            var matches = _main.Dev.WorkSample && project.NameWithOwner == "sample/Demo.App"
                ? project.Issues.Where(r => r.IsUnassignedBug).Select(r => r.Item).OrderBy(i => newest ? -i.Number : i.Number).Take(count).ToList()
                : await GitHubWork.UnassignedBugsAsync(project.Folder, project.NameWithOwner, newest, count, token);
            if (token.IsCancellationRequested) return;

            _bugs = matches;
            BugPreview = matches.Count == 0
                ? "No open, unassigned bugs found."
                : $"{matches.Count} of {count}  ·  " + string.Join("   ", matches.Select(i => $"#{i.Number}"));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded by another preview.
        }
        catch (Exception)
        {
            if (!token.IsCancellationRequested) BugPreview = "Could not load bugs. Check GitHub access and reopen setup.";
        }
    }

    #endregion

    #region Session instructions

    /// <summary>
    /// The editor is visible while the user reviews session instructions.
    /// </summary>
    [ObservableProperty]
    public partial bool EditingBatch { get; set; }

    /// <summary>
    /// Maximum concurrent workers requested from the selected orchestrator.
    /// </summary>
    [ObservableProperty]
    public partial string Parallelism { get; set; }

    /// <summary>
    /// Editable instructions without the per-run issue links and worker choices.
    /// </summary>
    [ObservableProperty]
    public partial string Instructions { get; set; } = "";

    /// <summary>
    /// Validation and save feedback.
    /// </summary>
    [ObservableProperty]
    public partial string BatchMessage { get; set; } = "";

    /// <summary>
    /// Review the batch or return to selection without losing local edits.
    /// </summary>
    [RelayCommand]
    private void ToggleEditor()
    {
        BatchMessage = "";
        EditingBatch = !EditingBatch;
    }

    /// <summary>
    /// Load a project override, the global preset, or the built-in bug sweep.
    /// </summary>
    private void LoadPreset()
    {
        var settings = _main.Settings;
        Instructions = IssueBatch.Preset(_repository, settings.ProjectIssuePrompts, settings.IssueBatchPrompt);
    }

    /// <summary>
    /// Save a prompt explicitly, or remove a project override to use the shared default.
    /// </summary>
    [RelayCommand]
    private void Preset(string scope)
    {
        var settings = _main.Settings;
        var key = _repository.ToLowerInvariant();
        if (scope == "global")
        {
            settings.ProjectIssuePrompts.Remove(key);
            LoadPreset();
            BatchMessage = "Using the shared default.";
        }
        else if (string.IsNullOrWhiteSpace(Instructions))
        {
            BatchMessage = "Enter instructions before saving.";
            return;
        }
        else if (scope == "project")
        {
            settings.ProjectIssuePrompts[key] = Instructions.Trim();
            BatchMessage = $"Saved for {_repository}.";
        }
        else
        {
            settings.IssueBatchPrompt = Instructions.Trim();
            BatchMessage = "Saved for projects without their own prompt.";
        }

        _main.SaveSettings();
    }

    /// <summary>
    /// Launch one orchestrator, link every selected issue to it and show its transcript.
    /// </summary>
    [RelayCommand]
    private async Task StartBatchAsync()
    {
        var rows = HasSelection ? SelectedRows().Select(r => r.Item).OrderBy(i => i.Number).ToList() : _bugs;
        if (!CanStart(rows, out var limit) || Project is not { } project) return;

        try
        {
            var worker = $"{Agents.Harness.Name} ({Agents.Worker!.Id})";
            var prompt = IssueBatch.Compose(_repository, rows, worker, limit, Instructions, preserveOrder: true);
            var title = $"{project.Name} · {string.Join(", ", rows.Take(5).Select(r => $"#{r.Number}"))}";
            if (rows.Count > 5) title += $" +{rows.Count - 5}";

            _main.Settings.IssueParallelism = limit;
            _main.SaveSettings();
            var session = await _main.StartBackgroundSessionAsync(project.Folder, prompt, title, Agents.Harness.Id, Agents.Lead!.Id, worktree: false);
            foreach (var row in rows) _started[row.Url] = session;

            Relink();
            ClearSelection();
            _main.ShowSession(session);
        }
        catch (Exception ex)
        {
            BatchMessage = ex.Message;
        }
    }

    /// <summary>
    /// Validate the checkout and all choices before sending a prompt.
    /// </summary>
    private bool CanStart(List<WorkItem> rows, out int limit)
    {
        limit = 0;
        if (IsLoading || rows.Count == 0 || (HasSelection && rows.Count != _checked.Count)) BatchMessage = "Wait for the repository list to finish refreshing.";
        else if (Agents.Lead is null || Agents.Worker is null) BatchMessage = "Choose both models before starting.";
        else if (!int.TryParse(Parallelism, out limit) || limit < 1) BatchMessage = "Enter a positive whole number for the worker limit.";
        else if (string.IsNullOrWhiteSpace(Instructions)) BatchMessage = "Enter session instructions.";
        else if (_main.Dev.WorkSample && _repository == "sample/Demo.App") BatchMessage = "Preview only. Sample issues cannot launch a session.";
        else if (!Directory.Exists(Project?.Folder)) BatchMessage = "This checkout is unavailable. Refresh the list.";
        else return true;

        return false;
    }

    #endregion
}
