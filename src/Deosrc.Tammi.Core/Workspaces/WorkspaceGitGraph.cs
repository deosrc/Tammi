using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Settings;
using LibGit2Sharp;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// The git graph of one of a workspace's repositories, or of one of its submodules, shown as a main area tab. Open
/// and close it with <see cref="WorkspaceGitGraphs"/>.
/// </summary>
/// <remarks>
/// <para>
/// The history is read a page at a time as the user scrolls, and laid out by <see cref="GitGraphLayout"/>. While the
/// graph is open it keeps its repository open, so pages after the first don't walk the history again.
/// </para>
/// <para>
/// Its methods read on a background thread, one at a time, and raise <see cref="Changed"/> when they're done.
/// </para>
/// </remarks>
public sealed class WorkspaceGitGraph : IMainAreaTab, IDisposable
{
    /// <summary>
    /// How many commits are read at a time.
    /// </summary>
    public const int PageSize = 500;

    /// <summary>
    /// How often <see cref="KeepFetchedAsync"/> fetches.
    /// </summary>
    public static readonly TimeSpan AutoFetchInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The shortest time from the end of one fetch to the start of an automatic one.
    /// </summary>
    public static readonly TimeSpan MinAutoFetchGap = TimeSpan.FromMinutes(1);

    private readonly IGitRepositoryReader _reader;
    private readonly IGitWorkingTree _workingTree;
    private readonly IGitSync _sync;
    private readonly IGitTags _tags;
    private readonly IGitBranches _branches;
    private readonly IGitStash _stash;
    private readonly IGitDiffs _diffs;
    private readonly ISettingsStore _settings;
    private readonly TimeProvider _timeProvider;
    // Held while git talks to the remote, so an automatic fetch and a fetch, pull or push don't run at once.
    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private long? _lastFetched;
    private bool _autoFetchPaused;
    private (GitDiffSource Source, string File, string? OldPath, string? Sha)? _diffRequest;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<GitGraphRow> _rows = [];
    private IReadOnlyDictionary<string, IReadOnlyList<GitReference>> _labels =
        new Dictionary<string, IReadOnlyList<GitReference>>();
    private readonly Dictionary<string, string?> _anchors = [];
    private IGitHistoryCursor? _cursor;
    private GitGraphLayout _layout = new();
    private bool _loaded;
    private CancellationTokenSource? _search;
    private volatile bool _disposed;
    private int _syncing;

    internal WorkspaceGitGraph(
        Workspace workspace,
        WorkspaceRepository repository,
        string? submodulePath,
        GitGraphScope scope,
        IGitRepositoryReader reader,
        IGitWorkingTree workingTree,
        IGitSync sync,
        IGitTags tags,
        IGitBranches branches,
        IGitStash stash,
        IGitDiffs diffs,
        ISettingsStore settings,
        TimeProvider timeProvider)
    {
        WorkspaceId = workspace.Id;
        Repository = repository;
        SubmodulePath = submodulePath;
        Scope = scope;
        _reader = reader;
        _workingTree = workingTree;
        _sync = sync;
        _tags = tags;
        _branches = branches;
        _stash = stash;
        _diffs = diffs;
        _settings = settings;
        _timeProvider = timeProvider;
        string worktree = workspace.GetWorktreePath(repository);
        Path = submodulePath is null
            ? worktree
            : System.IO.Path.Combine(worktree, submodulePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        Name = NameFor(repository, submodulePath);
        StartOrder = MainAreaTabOrder.Next();
    }

    internal WorkspaceGitGraph(
        string ownerPath,
        string path,
        IGitRepositoryReader reader,
        IGitWorkingTree workingTree,
        IGitSync sync,
        IGitTags tags,
        IGitBranches branches,
        IGitStash stash,
        IGitDiffs diffs,
        ISettingsStore settings,
        TimeProvider timeProvider)
    {
        WorkspaceId = StandaloneRepository.IdFor(ownerPath);
        path = StandaloneRepository.Normalize(path);
        Repository = StandaloneRepository.RepositoryOf(path);
        IsStandalone = true;
        IsPrimary = path == StandaloneRepository.Normalize(ownerPath);
        Scope = GitGraphScope.Everything;
        _reader = reader;
        _workingTree = workingTree;
        _sync = sync;
        _tags = tags;
        _branches = branches;
        _stash = stash;
        _diffs = diffs;
        _settings = settings;
        _timeProvider = timeProvider;
        Path = path;
        Name = "Git: " + Repository.FolderName;
        StartOrder = MainAreaTabOrder.Next();
    }

    /// <summary>
    /// Whether the graph is of a Local Repository opened outside any workspace. It always shows everything, and has
    /// no workspace branch or merge target.
    /// </summary>
    public bool IsStandalone { get; }

    /// <summary>
    /// Whether the graph is of the repository whose primary tab it is in, as opposed to one of its submodules or
    /// other worktrees. It's always shown, and isn't closed on its own.
    /// </summary>
    public bool IsPrimary { get; }

    /// <inheritdoc />
    public string WorkspaceId { get; }

    /// <summary>
    /// The tab's name: <c>Git: </c> and the repository's folder, followed by the submodule's path for a submodule,
    /// e.g. <c>Git: api</c> or <c>Git: api/libs/core</c>.
    /// </summary>
    public string Name { get; }

    /// <inheritdoc />
    public long StartOrder { get; }

    /// <summary>
    /// The workspace's repository the graph is of, or holds the submodule it's of.
    /// </summary>
    public WorkspaceRepository Repository { get; }

    /// <summary>
    /// The submodule's path in <see cref="Repository"/>, with <c>/</c> separators, or <see langword="null"/> for the
    /// repository itself.
    /// </summary>
    public string? SubmodulePath { get; }

    /// <summary>
    /// The working directory read: the Workspace Worktree, or the submodule's folder in it.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Which commits the graph shows.
    /// </summary>
    public GitGraphScope Scope { get; private set; }

    /// <summary>
    /// The rows read so far, newest first.
    /// </summary>
    public IReadOnlyList<GitGraphRow> Rows { get; private set; } = [];

    /// <summary>
    /// The repository's HEAD, branches and tags, as last read.
    /// </summary>
    public GitRefs Refs { get; private set; } = GitRefs.Empty;

    /// <summary>
    /// The names of the tags the remote has, as last read. Empty until it's been read, or if there's no remote.
    /// </summary>
    public IReadOnlySet<string> RemoteTags { get; private set; } = new HashSet<string>();

    /// <summary>
    /// The most lanes any row read so far uses.
    /// </summary>
    public int LaneCount { get; private set; }

    /// <summary>
    /// Whether every commit in the graph has been read.
    /// </summary>
    public bool IsComplete { get; private set; }

    /// <summary>
    /// Whether the graph is being read.
    /// </summary>
    public bool IsLoading { get; private set; }

    /// <summary>
    /// Why the graph couldn't be read, or <see langword="null"/> if it could (or hasn't been read yet).
    /// </summary>
    public string? Problem { get; private set; }

    /// <summary>
    /// The selected commit's row, or <see langword="null"/> if none is selected.
    /// </summary>
    public GitGraphRow? Selected { get; private set; }

    /// <summary>
    /// The files the selected commit changed, or <see langword="null"/> while they're read or if they couldn't be.
    /// </summary>
    public IReadOnlyList<CommitFileChange>? SelectedChanges { get; private set; }

    /// <summary>
    /// Why the selected commit's changed files couldn't be read, or <see langword="null"/>.
    /// </summary>
    public string? SelectedChangesProblem { get; private set; }

    /// <summary>
    /// The selected stash, or <see langword="null"/> if none is. Its changed files are in <see cref="SelectedChanges"/>,
    /// and the details panel is then for the stash.
    /// </summary>
    public GitStashEntry? SelectedStash { get; private set; }

    /// <summary>
    /// Whether the working changes are selected, instead of a commit. The details panel is then for making a commit.
    /// </summary>
    public bool IsWorkingChangesSelected { get; private set; }

    /// <summary>
    /// The changed files in the working directory and index, as last read, or <see langword="null"/> before they're
    /// read or if they couldn't be.
    /// </summary>
    public IReadOnlyList<FileChange>? WorkingChanges { get; private set; }

    /// <summary>
    /// The files with changes in the working directory that aren't staged, in path order.
    /// </summary>
    public IReadOnlyList<FileChange> UnstagedChanges => [.. (WorkingChanges ?? []).Where(change => change.IsUnstaged || change.IsConflicted)];

    /// <summary>
    /// The files with staged changes, in path order.
    /// </summary>
    public IReadOnlyList<FileChange> StagedChanges => [.. (WorkingChanges ?? []).Where(change => change.IsStaged)];

    /// <summary>
    /// The sha of the commit the working changes are on top of, or <see langword="null"/> if there are no commits yet.
    /// </summary>
    public string? HeadSha { get; private set; }

    /// <summary>
    /// The draft message of the next commit, as last read or saved.
    /// </summary>
    public string Message { get; private set; } = "";

    /// <summary>
    /// Why the working changes couldn't be read, or why staging or committing failed, or <see langword="null"/>.
    /// </summary>
    public string? WorkingChangesProblem { get; private set; }

    /// <summary>
    /// The merge, rebase, cherry-pick or revert that has stopped (usually for conflicts) and is waiting to be finished
    /// or aborted with <see cref="AbortInProgressOperationAsync"/>, or <see cref="GitInProgressOperation.None"/>.
    /// </summary>
    public GitInProgressOperation InProgressOperation { get; private set; }

    /// <summary>
    /// The file diff that's shown in place of the graph, or <see langword="null"/> if the graph is shown.
    /// </summary>
    public FileDiff? ActiveDiff { get; private set; }

    /// <summary>
    /// The whole text of the file before and after, to compare in an editor. <see langword="null"/> until
    /// <see cref="ActiveDiff"/> is read, and for a diff that isn't shown that way: a binary file, a submodule, a file
    /// with no changes or a <see cref="GitDiffSource.ConflictSides"/> diff.
    /// </summary>
    public FileVersions? ActiveVersions { get; private set; }

    /// <summary>
    /// Why the diff couldn't be read, or <see langword="null"/>. Set while <see cref="ActiveDiff"/> is.
    /// </summary>
    public string? DiffProblem { get; private set; }

    /// <summary>
    /// For a <see cref="GitDiffSource.ConflictSides"/> diff, the changes theirs made since the common ancestor.
    /// <see cref="ActiveDiff"/> has the changes ours made.
    /// </summary>
    public FileDiff? ActiveTheirsDiff { get; private set; }

    private readonly Dictionary<int, ConflictChoice> _conflictChoices = [];

    /// <summary>
    /// For a <see cref="GitDiffSource.ConflictSides"/> diff, the two sides lined up by their place in the file.
    /// </summary>
    public IReadOnlyList<ConflictRow> ConflictRows { get; private set; } = [];

    /// <summary>
    /// For a <see cref="GitDiffSource.ConflictSides"/> diff, the parts of the file that can be taken from either side.
    /// </summary>
    public IReadOnlyList<ConflictRegion> ConflictRegions { get; private set; } = [];

    private IReadOnlyList<string> _conflictBaseLines = [];

    /// <summary>
    /// For a <see cref="GitDiffSource.ConflictSides"/> diff, what the resolved file will be with the choices so far, as
    /// a diff from the common ancestor. A part that's still to be chosen is written with conflict markers.
    /// </summary>
    public FileDiff ConflictResultDiff
    {
        get
        {
            var decided = new Dictionary<int, ConflictChoice>();
            foreach (ConflictRegion region in ConflictRegions)
            {
                if (ConflictChoiceOf(region.Index) is { } choice)
                {
                    decided[region.Index] = choice;
                }
            }

            return ConflictResolver.ResultDiff(
                DiffTarget?.Path ?? "", _conflictBaseLines, ConflictRows, decided, _settings.Current.Git.DiffContextLines);
        }
    }

    /// <summary>
    /// What's chosen for a conflict region: the user's choice, else the one that needs no decision. <see langword="null"/>
    /// if the sides changed it differently and none has been made.
    /// </summary>
    public ConflictChoice? ConflictChoiceOf(int region) =>
        _conflictChoices.TryGetValue(region, out ConflictChoice choice)
            ? choice
            : ConflictRegions.FirstOrDefault(r => r.Index == region)?.DefaultChoice;

    /// <summary>
    /// How many regions the sides changed differently and that haven't been chosen yet.
    /// </summary>
    public int UndecidedConflicts => ConflictRegions.Count(region => ConflictChoiceOf(region.Index) is null);

    /// <summary>
    /// Chooses which sides' versions of a region go in the resolved file.
    /// </summary>
    public void SetConflictChoice(int region, ConflictChoice choice)
    {
        _conflictChoices[region] = choice;
        Changed?.Invoke();
    }

    /// <summary>
    /// Builds the resolved file from the choices, writes it and stages it, then goes back to the graph. A failure is
    /// left in <see cref="WorkingChangesProblem"/>. Does nothing while <see cref="UndecidedConflicts"/> isn't 0.
    /// </summary>
    public async Task StageConflictResolutionAsync()
    {
        if (DiffTarget is not { Source: GitDiffSource.ConflictSides, Path: { } file } || UndecidedConflicts > 0)
        {
            return;
        }

        var choices = ConflictRegions.ToDictionary(region => region.Index, region => ConflictChoiceOf(region.Index)!.Value);
        IReadOnlyList<ConflictRow> rows = ConflictRows;
        await ChangeIndexAsync(async token =>
        {
            IReadOnlyList<string> baseLines = await _workingTree.ReadConflictBaseLinesAsync(Path, file, token).ConfigureAwait(false);
            await _workingTree.ResolveConflictAsync(Path, file, ConflictResolver.Resolve(baseLines, rows, choices), token)
                .ConfigureAwait(false);
        }).ConfigureAwait(false);
        await RunAsync(CloseDiff).ConfigureAwait(false);
    }

    /// <summary>
    /// The file path and source of the diff shown, or <see langword="null"/> if the graph is shown.
    /// </summary>
    public (string Path, GitDiffSource Source)? DiffTarget { get; private set; }

    /// <summary>
    /// For a diff of a renamed file, the path it was renamed from, or <see langword="null"/>.
    /// </summary>
    public string? DiffOldPath => _diffRequest?.OldPath;

    /// <summary>
    /// The fetch, pull or push that's running, or <see langword="null"/> when none is.
    /// </summary>
    public GitSyncOperation? Syncing { get; private set; }

    /// <summary>
    /// Whether an automatic fetch is running. It isn't counted in <see cref="Syncing"/>.
    /// </summary>
    public bool IsAutoFetching { get; private set; }

    /// <summary>
    /// The last fetch, pull or push that failed, or <see langword="null"/> if the last one worked (or none has run).
    /// </summary>
    public GitSyncException? SyncProblem { get; private set; }

    /// <summary>
    /// What was last searched for, or an empty string if there's no search.
    /// </summary>
    public string SearchQuery { get; private set; } = "";

    /// <summary>
    /// The commits the last search found, newest first. Empty while it's running.
    /// </summary>
    public IReadOnlyList<string> SearchMatches { get; private set; } = [];

    /// <summary>
    /// Which of <see cref="SearchMatches"/> the search is at, or -1 if there are none.
    /// </summary>
    public int SearchIndex { get; private set; } = -1;

    /// <summary>
    /// Whether a search is running.
    /// </summary>
    public bool IsSearching { get; private set; }

    /// <summary>
    /// Why the last search failed, or <see langword="null"/>.
    /// </summary>
    public string? SearchProblem { get; private set; }

    /// <summary>
    /// Raised when the graph has been read, or the selection has changed. It can be raised on a background thread.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// The name of the graph tab for a repository, or one of its submodules.
    /// </summary>
    public static string NameFor(WorkspaceRepository repository, string? submodulePath)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return submodulePath is null ? $"Git: {repository.FolderName}" : $"Git: {repository.FolderName}/{submodulePath}";
    }

    /// <summary>
    /// The branches and tags that point to a commit, in the order of <see cref="GitRefs.References"/>.
    /// </summary>
    public IReadOnlyList<GitReference> LabelsFor(string sha) => _labels.GetValueOrDefault(sha) ?? [];

    /// <summary>
    /// Reads the first page, if the graph hasn't been read yet. Otherwise, as when its tab is shown again, reads it
    /// again if its refs have changed, and reads the working changes again, since files may have changed while the
    /// tab was hidden.
    /// </summary>
    public async Task LoadAsync()
    {
        if (!_loaded)
        {
            await RunAsync(() => Reload(0)).ConfigureAwait(false);
            return;
        }

        await RefreshIfChangedAsync().ConfigureAwait(false);
        await RefreshWorkingChangesAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the next page, unless every commit has been read.
    /// </summary>
    public Task LoadMoreAsync() => RunAsync(() =>
    {
        if (_cursor is not null && !IsComplete)
        {
            ReadPage(PageSize);
        }
    });

    /// <summary>
    /// Shows other commits, reading the graph again from the top, and keeps the choice in the settings, so graphs opened
    /// after this show the same. If the settings can't be saved, it only lasts until the app closes.
    /// </summary>
    public async Task SetScopeAsync(GitGraphScope scope)
    {
        bool changed = false;
        await RunAsync(() =>
        {
            if (scope != Scope)
            {
                // The matches were found among the other commits.
                EndSearch();
                Scope = scope;
                Reload(0);
                changed = true;
            }
        }).ConfigureAwait(false);

        if (!changed)
        {
            return;
        }

        try
        {
            await _settings.UpdateAsync(settings => settings with
            {
                Git = settings.Git with { GraphScope = scope },
            }).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not kept for next time.
        }
    }

    /// <summary>
    /// Reads the graph again from the top, as many commits as were read before, keeping the selection if it's still
    /// in the graph.
    /// </summary>
    public Task RefreshAsync() => RunAsync(() => Reload(Rows.Count));

    /// <summary>
    /// Reads the refs again and, only if they've changed (e.g. after a commit, fetch or checkout), the graph too.
    /// Does nothing until the graph has been read.
    /// </summary>
    public Task RefreshIfChangedAsync() => RunAsync(() =>
    {
        if (!_loaded)
        {
            return;
        }

        if (Problem is not null || !RefsUnchanged())
        {
            Reload(Rows.Count);
        }
    });

    /// <summary>
    /// Selects a commit that's been read, and reads the files it changed. <see langword="null"/>, or a commit that
    /// hasn't been read, clears the selection.
    /// </summary>
    public Task SelectAsync(string? sha) => RunAsync(() =>
    {
        ClearDiff();
        IsWorkingChangesSelected = false;
        SelectedStash = null;
        Select(sha);
    });

    /// <summary>
    /// Searches the history, as <see cref="IGitRepositoryReader.SearchHistory"/> does, and selects the newest match,
    /// reading as far as it. If it's not among the commits shown, shows everything, without changing the settings.
    /// An empty query clears the search, and a search replaces one that's still running.
    /// </summary>
    public async Task SearchAsync(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        EndSearch();
        query = query.Trim();
        if (query.Length == 0 || _disposed)
        {
            Changed?.Invoke();
            return;
        }

        var search = new CancellationTokenSource();
        _search = search;
        SearchQuery = query;
        IsSearching = true;
        Changed?.Invoke();

        GitSearchResult result;
        try
        {
            // Not through RunAsync: it reads the repository on its own, so the graph can be used while it runs.
            HistoryOptions options = OptionsFor(Scope);
            result = await Task.Run(() => _reader.SearchHistory(Path, query, options, search.Token), search.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            if (_search == search)
            {
                IsSearching = false;
                SearchProblem = ex.Message;
                Changed?.Invoke();
            }

            return;
        }

        if (_search != search)
        {
            return;
        }

        if (result.IsOutsideOptions)
        {
            await RunAsync(() =>
            {
                if (_search == search && Scope != GitGraphScope.Everything)
                {
                    Scope = GitGraphScope.Everything;
                    Reload(0);
                }
            }).ConfigureAwait(false);
        }

        if (_search != search)
        {
            return;
        }

        IsSearching = false;
        SearchMatches = result.Shas;
        SearchIndex = result.Shas.Count > 0 ? 0 : -1;
        Changed?.Invoke();
        await ShowMatchAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Selects the next older match, or the newest after the oldest.
    /// </summary>
    public Task NextMatchAsync() => MoveMatchAsync(1);

    /// <summary>
    /// Selects the next newer match, or the oldest after the newest.
    /// </summary>
    public Task PreviousMatchAsync() => MoveMatchAsync(-1);

    /// <summary>
    /// Forgets the search, stopping it if it's running. The selection stays.
    /// </summary>
    public void ClearSearch()
    {
        EndSearch();
        Changed?.Invoke();
    }

    private Task MoveMatchAsync(int step)
    {
        if (SearchMatches.Count == 0)
        {
            return Task.CompletedTask;
        }

        SearchIndex = (SearchIndex + step + SearchMatches.Count) % SearchMatches.Count;
        Changed?.Invoke();
        return ShowMatchAsync();
    }

    private Task ShowMatchAsync() => RunAsync(() =>
    {
        // Read here, so that of several moves made while the graph was busy, the last is the one shown.
        IReadOnlyList<string> matches = SearchMatches;
        int index = SearchIndex;
        if (index < 0 || index >= matches.Count)
        {
            return;
        }

        string sha = matches[index];
        while (_cursor is not null && !IsComplete && !_rows.Exists(row => row.Commit.Sha == sha))
        {
            ReadPage(PageSize);
        }

        ClearDiff();
        IsWorkingChangesSelected = false;
        Select(sha);
    });

    private void EndSearch()
    {
        _search?.Cancel();
        _search = null;
        SearchQuery = "";
        SearchMatches = [];
        SearchIndex = -1;
        IsSearching = false;
        SearchProblem = null;
    }

    /// <summary>
    /// Selects a stash, and reads the files it changed.
    /// </summary>
    public Task SelectStashAsync(GitStashEntry stash) => RunAsync(() =>
    {
        ClearDiff();
        IsWorkingChangesSelected = false;
        Selected = null;
        SelectStash(stash);
    });

    /// <summary>
    /// Selects the working changes, reads them and the saved commit message.
    /// </summary>
    public Task SelectWorkingChangesAsync() => RunAsync(() =>
    {
        ClearDiff();
        Selected = null;
        SelectedStash = null;
        SelectedChanges = null;
        SelectedChangesProblem = null;
        IsWorkingChangesSelected = true;
        ReadWorkingChanges(readMessage: true);
    });

    /// <summary>
    /// Reads the working changes again, e.g. after a file changed. Does nothing until the graph has been read.
    /// </summary>
    public Task RefreshWorkingChangesAsync() => RunAsync(() =>
    {
        if (_loaded)
        {
            ReadWorkingChanges(readMessage: false);
        }
    });

    /// <summary>
    /// Stages the changes to files.
    /// </summary>
    public Task StageAsync(IReadOnlyCollection<FileChange> files) =>
        ChangeIndexAsync(token => _workingTree.StageAsync(Path, PathsOf(files), token));

    /// <summary>
    /// Unstages the changes to files.
    /// </summary>
    public Task UnstageAsync(IReadOnlyCollection<FileChange> files) =>
        ChangeIndexAsync(token => _workingTree.UnstageAsync(Path, PathsOf(files), token));

    /// <summary>
    /// Discards the unstaged changes to files: restores them from the index, and deletes the untracked ones. The
    /// changes can't be brought back.
    /// </summary>
    public Task DiscardAsync(IReadOnlyCollection<FileChange> files) =>
        ChangeIndexAsync(token => _workingTree.DiscardAsync(
            Path,
            [.. PathsOf(files.Where(file => !file.IsUntracked && !file.IsUnstagedRename)),
                .. files.Where(file => file.IsUnstagedRename).Select(file => file.OldPath!)],
            [.. PathsOf(files.Where(file => file.IsUntracked)),
                .. files.Where(file => file.IsUnstagedRename).Select(file => file.Path)],
            token));

    /// <summary>
    /// Discards every unstaged change in the working directory. Staged changes are kept.
    /// </summary>
    public Task DiscardAllAsync() => ChangeIndexAsync(token => _workingTree.DiscardAllAsync(Path, token));

    /// <summary>
    /// What the user has asked to discard, and has yet to confirm, or <see langword="null"/>.
    /// </summary>
    public DiscardRequest? PendingDiscard { get; private set; }

    /// <summary>
    /// Asks the user to confirm discarding unstaged changes, which can't be undone.
    /// </summary>
    /// <param name="files">The files to discard, or <see langword="null"/> for every unstaged change.</param>
    public void RequestDiscard(IReadOnlyCollection<FileChange>? files)
    {
        PendingDiscard = new DiscardRequest(files is null ? null : [.. files]);
        Changed?.Invoke();
    }

    /// <summary>
    /// Discards what was asked for, once the user has confirmed.
    /// </summary>
    public async Task ConfirmDiscardAsync()
    {
        DiscardRequest? request = PendingDiscard;
        PendingDiscard = null;
        if (request is null)
        {
            return;
        }

        await (request.Files is null ? DiscardAllAsync() : DiscardAsync(request.Files)).ConfigureAwait(false);
    }

    /// <summary>
    /// Forgets the request to discard changes.
    /// </summary>
    public void CancelDiscard()
    {
        if (PendingDiscard is not null)
        {
            PendingDiscard = null;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// What the user has asked to reset the current branch to, and has yet to confirm, or <see langword="null"/>.
    /// </summary>
    public ResetRequest? PendingReset { get; private set; }

    /// <summary>
    /// Asks the user to confirm resetting the current branch to a commit.
    /// </summary>
    public void RequestReset(string sha, GitResetMode mode)
    {
        PendingReset = new ResetRequest(sha, mode);
        Changed?.Invoke();
    }

    /// <summary>
    /// Resets the current branch as was asked for, once the user has confirmed.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="WorkingChangesProblem"/> says why.</returns>
    public async Task<bool> ConfirmResetAsync()
    {
        ResetRequest? request = PendingReset;
        PendingReset = null;
        return request is not null && await ResetAsync(request.Sha, request.Mode).ConfigureAwait(false);
    }

    /// <summary>
    /// Forgets the request to reset.
    /// </summary>
    public void CancelReset()
    {
        if (PendingReset is not null)
        {
            PendingReset = null;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Moves the current branch to a commit, and resets the index and working directory as the mode says. Then reads
    /// the graph again.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="WorkingChangesProblem"/> says why.</returns>
    public async Task<bool> ResetAsync(string sha, GitResetMode mode)
    {
        bool worked = false;
        try
        {
            await _workingTree.ResetAsync(Path, sha, mode).ConfigureAwait(false);
            WorkingChangesProblem = null;
            worked = true;
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            WorkingChangesProblem = ex.Message;
        }

        // The branch, index and files may have changed even when it failed part way.
        await RunAsync(() => Reload(Rows.Count)).ConfigureAwait(false);
        return worked;
    }

    /// <summary>
    /// Saves the draft of the next commit's message.
    /// </summary>
    public async Task SaveMessageAsync(string message)
    {
        Message = message;
        try
        {
            await _workingTree.WriteMessageAsync(Path, message).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            WorkingChangesProblem = ex.Message;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Commits what's staged, then shows the new commit.
    /// </summary>
    /// <returns>Whether the commit was made. If not, <see cref="WorkingChangesProblem"/> says why.</returns>
    public async Task<bool> CommitAsync(string message)
    {
        bool committed = false;
        try
        {
            await _workingTree.CommitAsync(Path, message).ConfigureAwait(false);
            committed = true;
            Message = "";
            WorkingChangesProblem = null;
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            WorkingChangesProblem = ex.Message;
        }

        if (committed)
        {
            await RunAsync(() =>
            {
                Reload(0);
                IsWorkingChangesSelected = true;
                ReadWorkingChanges(readMessage: false);
            }).ConfigureAwait(false);
        }
        else
        {
            await RefreshWorkingChangesAsync().ConfigureAwait(false);
        }

        return committed;
    }

    /// <summary>
    /// Fetches now and then every <see cref="AutoFetchInterval"/> until cancelled, as <see cref="AutoFetchAsync"/>
    /// does. Run it while the graph is shown. Cancelling doesn't stop a fetch that has started.
    /// </summary>
    public async Task KeepFetchedAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(AutoFetchInterval, _timeProvider);
            do
            {
                await AutoFetchAsync().ConfigureAwait(false);
            }
            while (!_disposed && await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // The graph is no longer shown.
        }
    }

    /// <summary>
    /// Fetches in the background, then reads the graph again if the refs have changed. A failure isn't reported, and
    /// <see cref="SyncProblem"/> is left as it was.
    /// </summary>
    /// <remarks>
    /// It does nothing while <see cref="GitSettings.AutoFetch"/> is off, within <see cref="MinAutoFetchGap"/> of the last fetch, or while a fetch, pull or push is
    /// running. After the remote refuses authentication it also does nothing, so a credential prompt doesn't keep coming
    /// back, until a fetch, pull or push works.
    /// </remarks>
    public async Task AutoFetchAsync()
    {
        if (_disposed
            || !_settings.Current.Git.AutoFetch
            || _autoFetchPaused
            || (_lastFetched is { } last && _timeProvider.GetElapsedTime(last) < MinAutoFetchGap)
            || !_syncGate.Wait(0))
        {
            return;
        }

        try
        {
            IsAutoFetching = true;
            Changed?.Invoke();
            await _sync.FetchAsync(Path).ConfigureAwait(false);
        }
        catch (GitSyncException ex)
        {
            _autoFetchPaused = ex.Failure == GitSyncFailure.Authentication;
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            // The next one tries again.
        }
        finally
        {
            _lastFetched = _timeProvider.GetTimestamp();
            IsAutoFetching = false;
            _syncGate.Release();
        }

        // A fetch that failed for one remote may still have updated others.
        await RefreshIfChangedAsync().ConfigureAwait(false);
        Changed?.Invoke();
    }

    /// <summary>
    /// Fetches, pulls or pushes, then reads the graph again so the new commits and branches show. Does nothing while
    /// another of them is running, and waits for an
    /// automatic fetch to finish first. <see cref="Syncing"/> follows it, and a failure is
    /// left in <see cref="SyncProblem"/>.
    /// </summary>
    /// <returns>Whether it worked.</returns>
    public Task<bool> SyncAsync(GitSyncOperation operation) => SyncAsync(operation, force: false);

    /// <summary>
    /// Force pushes the checked-out branch with <c>--force-with-lease</c> and <c>--force-if-includes</c>, for when <see cref="SyncProblem"/> says
    /// <see cref="GitSyncFailure.ForcePushRequired"/> and the user has agreed. Otherwise as <see cref="SyncAsync(GitSyncOperation)"/>.
    /// </summary>
    /// <returns>Whether it worked.</returns>
    public Task<bool> ForcePushAsync() => SyncAsync(GitSyncOperation.Push, force: true);

    private async Task<bool> SyncAsync(GitSyncOperation operation, bool force)
    {
        if (_disposed || Interlocked.CompareExchange(ref _syncing, 1, 0) == 1)
        {
            return false;
        }

        Syncing = operation;
        SyncProblem = null;
        Changed?.Invoke();

        bool worked = false;
        await _syncGate.WaitAsync().ConfigureAwait(false);
        try
        {
            Task task = operation switch
            {
                GitSyncOperation.Fetch => _sync.FetchAsync(Path),
                GitSyncOperation.Pull => _sync.PullAsync(Path),
                _ => _sync.PushAsync(Path, force: force),
            };
            await task.ConfigureAwait(false);
            worked = true;
            _autoFetchPaused = false;
        }
        catch (GitSyncException ex)
        {
            // A conflicted merge or rebase is shown by the in-progress banner instead.
            SyncProblem = ex.Failure == GitSyncFailure.Conflict && await StoppedOnConflictsAsync(includeStatus: false).ConfigureAwait(false)
                ? null
                : ex;
        }
        catch (GitException ex)
        {
            SyncProblem = new GitSyncException(operation, GitSyncFailure.Other, ex.Message, "", ex);
        }
        finally
        {
            if (operation == GitSyncOperation.Fetch)
            {
                _lastFetched = _timeProvider.GetTimestamp();
            }

            _syncGate.Release();
            Syncing = null;
            Volatile.Write(ref _syncing, 0);
        }

        // The refs, and after a pull or a conflicted one the working changes, have changed even when it failed.
        await RunAsync(() => Reload(Rows.Count)).ConfigureAwait(false);
        return worked;
    }

    /// <summary>
    /// The last tag action that failed, or <see langword="null"/> if the last one worked (or none has run).
    /// </summary>
    public string? TagProblem { get; private set; }

    /// <summary>
    /// Creates a lightweight tag on a commit, then reads the graph again so it shows.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="TagProblem"/> says why.</returns>
    public Task<bool> CreateTagAsync(string name, string sha) =>
        ChangeTagsAsync(token => _tags.CreateAsync(Path, name, sha, token));

    /// <summary>
    /// Pushes a tag to the remote.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="TagProblem"/> says why.</returns>
    public Task<bool> PushTagAsync(string name) => ChangeTagsAsync(token => _tags.PushAsync(Path, name, token));

    /// <summary>
    /// Deletes a tag locally and, if the remote has it, there too.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="TagProblem"/> says why.</returns>
    public Task<bool> DeleteTagAsync(string name) => ChangeTagsAsync(token => _tags.DeleteAsync(Path, name, token));

    /// <summary>
    /// Finds the remote that tags are pushed to, or <see langword="null"/> if there's none.
    /// </summary>
    public async Task<string?> TagRemoteAsync()
    {
        try
        {
            return await _tags.GetRemoteAsync(Path).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds out whether the remote has a tag. Contacts the remote, so it can be slow.
    /// </summary>
    public async Task<bool> TagExistsOnRemoteAsync(string name)
    {
        try
        {
            return await _tags.ExistsOnRemoteAsync(Path, name).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Clears <see cref="TagProblem"/>, once the user has seen it.
    /// </summary>
    public void DismissTagProblem()
    {
        if (TagProblem is not null)
        {
            TagProblem = null;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Asks the remote which tags it has, without holding up the graph, then redraws so their badges show it.
    /// </summary>
    private async Task RefreshRemoteTagsAsync()
    {
        try
        {
            IReadOnlySet<string> found = await _tags.ListRemoteAsync(Path).ConfigureAwait(false);
            RemoteTags = found;
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            // The badges just don't show the remote icon.
        }
    }

    private async Task<bool> ChangeTagsAsync(Func<CancellationToken, Task> change)
    {
        bool worked = false;
        try
        {
            await change(CancellationToken.None).ConfigureAwait(false);
            TagProblem = null;
            worked = true;
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            TagProblem = ex.Message;
        }

        // Tags may have changed even when it failed part way.
        await RunAsync(() => Reload(Rows.Count)).ConfigureAwait(false);
        return worked;
    }

    /// <summary>
    /// The last branch action that failed, or <see langword="null"/> if the last one worked (or none has run).
    /// </summary>
    public string? BranchProblem { get; private set; }

    /// <summary>
    /// Creates a local branch on a commit, and optionally checks it out.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="BranchProblem"/> says why.</returns>
    public Task<bool> CreateBranchAsync(string name, string sha, bool checkout) =>
        ChangeBranchesAsync(token => _branches.CreateAsync(Path, name, sha, checkout, token));

    /// <summary>
    /// Checks out a local branch, or a local branch that tracks a remote-tracking branch.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="BranchProblem"/> says why.</returns>
    public Task<bool> CheckoutBranchAsync(string name) => ChangeBranchesAsync(token => _branches.CheckoutAsync(Path, name, token));

    /// <summary>
    /// Compares the local branch of the same name as a remote-tracking branch with it.
    /// </summary>
    public Task<LocalBranchRelation> CompareWithLocalBranchAsync(string remoteBranch) => _branches.CompareWithLocalAsync(Path, remoteBranch);

    /// <summary>
    /// Checks out the local branch of a remote-tracking branch's name, and brings the remote branch's commits in as asked.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="BranchProblem"/> says why.</returns>
    public Task<bool> CheckoutRemoteBranchAsync(string remoteBranch, RemoteCheckoutIntegration integration) =>
        ChangeBranchesAsync(token => _branches.CheckoutRemoteAsync(Path, remoteBranch, integration, token));

    /// <summary>
    /// Merges a local or remote-tracking branch (such as <c>origin/feature</c>) into the checked out branch.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="BranchProblem"/> says why.</returns>
    public Task<bool> MergeBranchAsync(string name) => ChangeBranchesAsync(token => _branches.MergeAsync(Path, name, token));

    /// <summary>
    /// Rebases the checked out branch onto a local or remote-tracking branch.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="BranchProblem"/> says why.</returns>
    public Task<bool> RebaseBranchAsync(string name) => ChangeBranchesAsync(token => _branches.RebaseAsync(Path, name, token));

    /// <summary>
    /// Renames a local branch. Its remote branch isn't renamed.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="BranchProblem"/> says why.</returns>
    public Task<bool> RenameBranchAsync(string name, string newName) =>
        ChangeBranchesAsync(token => _branches.RenameAsync(Path, name, newName, token));

    /// <summary>
    /// Deletes a local branch, the remote branch it tracks, or both.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="BranchProblem"/> says why.</returns>
    public Task<bool> DeleteBranchAsync(string name, bool deleteLocal, bool deleteRemote) =>
        ChangeBranchesAsync(token => _branches.DeleteAsync(Path, name, deleteLocal, deleteRemote, token));

    /// <summary>
    /// Deletes a remote branch, given as a remote-tracking name such as <c>origin/feature</c>.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="BranchProblem"/> says why.</returns>
    public Task<bool> DeleteRemoteBranchAsync(string remoteBranch) =>
        ChangeBranchesAsync(token => _branches.DeleteRemoteAsync(Path, remoteBranch, token));

    /// <summary>
    /// Finds the remote branch a local branch tracks, or <see langword="null"/> if it has none.
    /// </summary>
    public async Task<GitUpstream?> BranchUpstreamAsync(string name)
    {
        try
        {
            return await _branches.GetUpstreamAsync(Path, name).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether a local branch is the workspace's branch, which can't be renamed or deleted from here.
    /// </summary>
    public bool IsWorkspaceBranch(string name) => !IsStandalone && SubmodulePath is null && name == Repository.Branch;

    /// <summary>
    /// Clears <see cref="BranchProblem"/>, once the user has seen it.
    /// </summary>
    public void DismissBranchProblem()
    {
        if (BranchProblem is not null)
        {
            BranchProblem = null;
            Changed?.Invoke();
        }
    }

    /// The stashes, newest first, as last read.
    /// </summary>
    public IReadOnlyList<GitStashEntry> Stashes { get; private set; } = [];

    /// <summary>
    /// Why the last stash, apply, pop or drop failed, or <see langword="null"/> if the last one worked (or none has run).
    /// </summary>
    public string? StashProblem { get; private set; }

    /// <summary>
    /// Stashes changes, including new files.
    /// </summary>
    /// <param name="files">The files to stash, or <see langword="null"/> to stash every change.</param>
    /// <param name="message">What to call the stash, or <see langword="null"/> for git's own.</param>
    /// <returns>Whether it worked. If not, <see cref="StashProblem"/> says why.</returns>
    public Task<bool> StashAsync(IReadOnlyCollection<FileChange>? files = null, string? message = null) =>
        ChangeStashAsync(token => _stash.PushAsync(Path, files is null ? null : PathsOf(files), message, token));

    /// <summary>
    /// Applies a stash to the working directory and keeps it.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="StashProblem"/> says why.</returns>
    public Task<bool> ApplyStashAsync(GitStashEntry stash) =>
        ChangeStashAsync(async token => { await _stash.ApplyAsync(Path, stash.Index, token).ConfigureAwait(false); return true; });

    /// <summary>
    /// Applies a stash to the working directory and drops it. A stash that conflicts is kept.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="StashProblem"/> says why.</returns>
    public Task<bool> PopStashAsync(GitStashEntry stash) =>
        ChangeStashAsync(async token => { await _stash.PopAsync(Path, stash.Index, token).ConfigureAwait(false); return true; });

    /// <summary>
    /// Deletes a stash without applying it.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="StashProblem"/> says why.</returns>
    public Task<bool> DropStashAsync(GitStashEntry stash) =>
        ChangeStashAsync(async token => { await _stash.DropAsync(Path, stash.Index, token).ConfigureAwait(false); return true; });

    /// <summary>
    /// The stash the user has asked to drop, and has yet to confirm, or <see langword="null"/>.
    /// </summary>
    public GitStashEntry? DropRequest { get; private set; }

    /// <summary>
    /// Asks the user to confirm dropping a stash, which can't be undone.
    /// </summary>
    public void RequestDropStash(GitStashEntry stash)
    {
        DropRequest = stash;
        Changed?.Invoke();
    }

    /// <summary>
    /// Drops the stash that was asked for, once the user has confirmed.
    /// </summary>
    /// <returns>Whether it worked. If not, <see cref="StashProblem"/> says why.</returns>
    public async Task<bool> ConfirmDropStashAsync()
    {
        GitStashEntry? stash = DropRequest;
        DropRequest = null;
        return stash is not null && await DropStashAsync(stash).ConfigureAwait(false);
    }

    /// <summary>
    /// Forgets the request to drop a stash.
    /// </summary>
    public void CancelDropStash()
    {
        if (DropRequest is not null)
        {
            DropRequest = null;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Clears <see cref="StashProblem"/>, once the user has seen it.
    /// </summary>
    public void DismissStashProblem()
    {
        if (StashProblem is not null)
        {
            StashProblem = null;
            Changed?.Invoke();
        }
    }

    private async Task<bool> ChangeBranchesAsync(Func<CancellationToken, Task> change)
    {
        bool worked = false;
        try
        {
            await change(CancellationToken.None).ConfigureAwait(false);
            BranchProblem = null;
            worked = true;
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            // A merge or rebase that stopped on conflicts is shown by the in-progress banner instead.
            BranchProblem = await StoppedOnConflictsAsync(includeStatus: false).ConfigureAwait(false) ? null : ex.Message;
        }

        // Branches (and, after a checkout, the working files) may have changed even when it failed part way.
        await RunAsync(() =>
        {
            Reload(Rows.Count);
        }).ConfigureAwait(false);
        return worked;
    }

    private async Task<bool> StoppedOnConflictsAsync(bool includeStatus)
    {
        try
        {
            return await _workingTree.GetInProgressOperationAsync(Path).ConfigureAwait(false) != GitInProgressOperation.None
                || (includeStatus && _reader.ReadStatus(Path).Changes.Any(change => change.IsConflicted));
        }
        catch (Exception ex) when (ex is GitException or LibGit2SharpException or IOException)
        {
            return false;
        }
    }

    private async Task<bool> ChangeStashAsync(Func<CancellationToken, Task<bool>> change)
    {
        bool worked = false;
        try
        {
            worked = await change(CancellationToken.None).ConfigureAwait(false);
            StashProblem = worked ? null : "There was nothing to stash.";
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            // Conflicted files show in the working changes.
            StashProblem = await StoppedOnConflictsAsync(includeStatus: true).ConfigureAwait(false) ? null : ex.Message;
        }

        // A conflicted apply or pop changes the working directory even though it failed.
        await RunAsync(() => ReadWorkingChanges(readMessage: false)).ConfigureAwait(false);
        return worked;
    }

    /// <summary>
    /// Clears <see cref="SyncProblem"/>, once the user has seen it.
    /// </summary>
    public void DismissSyncProblem()
    {
        if (SyncProblem is not null)
        {
            SyncProblem = null;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Shows the diff of a file in place of the graph.
    /// </summary>
    /// <param name="source">Which two states to compare.</param>
    /// <param name="file">The file's path.</param>
    /// <param name="oldPath">For a rename, the path the file was renamed from.</param>
    /// <param name="sha">For <see cref="GitDiffSource.Commit"/>, the commit.</param>
    public Task OpenDiffAsync(GitDiffSource source, string file, string? oldPath = null, string? sha = null) => RunAsync(() =>
    {
        if (DiffTarget != (file, source))
        {
            // Choices are for one file, and kept while it's shown again.
            _conflictChoices.Clear();
        }

        DiffTarget = (file, source);
        _diffRequest = (source, file, oldPath, sha);
        ActiveDiff = null;
        ActiveVersions = null;
        ActiveTheirsDiff = null;
        DiffProblem = null;
        Changed?.Invoke();
        ReadActiveDiff();
    });

    /// <summary>
    /// Reads the shown diff again, e.g. after the context lines setting changed. Does nothing if no diff is
    /// shown. The old diff stays until the new one is read.
    /// </summary>
    public Task ReloadDiffAsync() => RunAsync(() =>
    {
        if (_diffRequest is not null)
        {
            ReadActiveDiff();
        }
    });

    private void ReadActiveDiff()
    {
        if (_diffRequest is not { } request)
        {
            return;
        }

        try
        {
            GitDiffOptions options = _settings.Current.Git.DiffOptions;
            if (request.Source == GitDiffSource.ConflictSides)
            {
                ActiveDiff = _diffs.ReadAsync(Path, GitDiffSource.ConflictOurs, request.File, options).GetAwaiter().GetResult();
                ActiveTheirsDiff = _diffs.ReadAsync(Path, GitDiffSource.ConflictTheirs, request.File, options).GetAwaiter().GetResult();
                ConflictRows = ConflictSideAligner.Align(ActiveDiff, ActiveTheirsDiff);
                ConflictRegions = ConflictResolver.Regions(ConflictRows);
                _conflictBaseLines = _workingTree.ReadConflictBaseLinesAsync(Path, request.File).GetAwaiter().GetResult();
            }
            else
            {
                FileDiff diff = _diffs.ReadAsync(Path, request.Source, request.File, options, request.OldPath, request.Sha)
                    .GetAwaiter().GetResult();
                // The texts first, so they're there as soon as the diff is.
                ActiveVersions = diff.IsBinary || diff.IsSubmodule || diff.Hunks.Count == 0
                    ? null
                    : _reader.ReadVersions(Path, request.Source, request.File, diff.OldPath ?? request.OldPath, request.Sha);
                ActiveDiff = diff;
                ActiveTheirsDiff = null;
            }

            DiffProblem = null;
        }
        catch (Exception ex) when (IsReadError(ex) || ex is GitCommandException or GitNotInstalledException)
        {
            DiffProblem = ex.Message;
        }
    }

    /// <summary>
    /// Shows the graph again.
    /// </summary>
    public void CloseDiff()
    {
        ClearDiff();
        Changed?.Invoke();
    }

    private void ClearDiff()
    {
        _diffRequest = null;
        DiffTarget = null;
        ActiveDiff = null;
        ActiveVersions = null;
        ActiveTheirsDiff = null;
        ConflictRows = [];
        ConflictRegions = [];
        _conflictBaseLines = [];
        DiffProblem = null;
    }

    /// <summary>
    /// Closes the repository. A read that's under way finishes first, and then closes it. Reads asked for afterwards do
    /// nothing.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _search?.Cancel();
        if (_gate.Wait(0))
        {
            CloseCursor();
            _gate.Release();
        }
    }

    private static string[] PathsOf(IEnumerable<FileChange> files) =>
        [.. files.SelectMany(file => file.OldPath is null ? [file.Path] : new[] { file.Path, file.OldPath }).Distinct()];

    /// <summary>
    /// Abandons the merge, rebase, cherry-pick or revert that's in progress, restoring the branch and working directory
    /// to how they were before it started. A failure is left in <see cref="WorkingChangesProblem"/>.
    /// </summary>
    public async Task AbortInProgressOperationAsync()
    {
        await ChangeIndexAsync(token => _workingTree.AbortInProgressOperationAsync(Path, token)).ConfigureAwait(false);
        await RunAsync(() => Reload(Rows.Count)).ConfigureAwait(false);
    }

    /// <summary>
    /// Resolves a conflicted file by keeping one side's version of it whole, and stages it.
    /// </summary>
    public Task ResolveConflictAsync(FileChange file, GitConflictSide side) =>
        ChangeIndexAsync(token => _workingTree.ResolveConflictAsync(Path, file.Path, side, token));

    private async Task ChangeIndexAsync(Func<CancellationToken, Task> change)
    {
        try
        {
            await change(CancellationToken.None).ConfigureAwait(false);
            WorkingChangesProblem = null;
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            WorkingChangesProblem = ex.Message;
        }

        await RefreshWorkingChangesAsync().ConfigureAwait(false);
    }

    private void ReadWorkingChanges(bool readMessage)
    {
        try
        {
            Deosrc.Tammi.Core.Git.RepositoryStatus status = _reader.ReadStatus(Path);
            // A submodule on a different commit from the recorded one is a change to stage and commit too.
            WorkingChanges =
            [
                .. status.Changes
                    .Concat(status.Submodules.Select(FileChange.ForSubmodule).OfType<FileChange>())
                    .OrderBy(change => change.Path, StringComparer.Ordinal),
            ];
            HeadSha = status.HeadSha;
            InProgressOperation = _workingTree.GetInProgressOperationAsync(Path).GetAwaiter().GetResult();
            IReadOnlyList<GitStashEntry> stashes = AnchorStashes(_stash.ListAsync(Path).GetAwaiter().GetResult());
            if (!stashes.SequenceEqual(Stashes))
            {
                // Only replaced when they've changed, so the view can tell by reference.
                Stashes = stashes;
            }

            if (SelectedStash is { } selectedStash)
            {
                // Follow the selected stash as the others come and go and its index changes, or let go of it when it's gone.
                GitStashEntry? current = Stashes.FirstOrDefault(stash => stash.Sha == selectedStash.Sha);
                if (current is null)
                {
                    ClearDiff();
                    SelectedStash = null;
                    SelectedChanges = null;
                    SelectedChangesProblem = null;
                }
                else
                {
                    SelectedStash = current;
                }
            }

            if (IsWorkingChangesSelected && WorkingChanges.Count == 0)
            {
                // The row is gone (e.g. after a commit), so show HEAD's commit instead.
                IsWorkingChangesSelected = false;
                Select(HeadSha);
            }

            if (readMessage)
            {
                Message = _workingTree.ReadMessageAsync(Path).GetAwaiter().GetResult();
            }
        }
        catch (Exception ex) when (ex is GitException or LibGit2SharpException or IOException or UnauthorizedAccessException)
        {
            WorkingChanges = null;
            WorkingChangesProblem = ex.Message;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Stashes made on a commit the graph doesn't show are drawn on the nearest commit it does: where that commit's
    /// branch joins HEAD's history.
    /// </summary>
    private IReadOnlyList<GitStashEntry> AnchorStashes(IReadOnlyList<GitStashEntry> stashes)
    {
        var shown = _rows.Select(row => row.Commit.Sha).ToHashSet();
        var anchored = new List<GitStashEntry>();
        foreach (GitStashEntry stash in stashes)
        {
            string? anchor = stash.BaseSha;
            if (stash.BaseSha.Length > 0 && !shown.Contains(stash.BaseSha))
            {
                if (!_anchors.TryGetValue(stash.BaseSha, out anchor))
                {
                    anchor = _stash.FindMergeBaseWithHeadAsync(Path, stash.BaseSha).GetAwaiter().GetResult();
                    _anchors[stash.BaseSha] = anchor;
                }
            }

            anchored.Add(stash with { AnchorSha = anchor });
        }

        return anchored;
    }

    /// <summary>
    /// Opens the history again with the current scope and reads at least `count` commits.
    /// </summary>
    private void Reload(int count)
    {
        string? selected = Selected?.Commit.Sha;
        string? selectedStash = SelectedStash?.Sha;
        CloseCursor();
        _rows.Clear();
        _anchors.Clear();
        _layout = new GitGraphLayout();
        LaneCount = 0;
        IsComplete = false;
        Selected = null;
        SelectedChanges = null;
        SelectedChangesProblem = null;
        _loaded = true;

        try
        {
            Refs = _reader.ReadRefs(Path);
            _labels = Refs.References
                .GroupBy(reference => reference.TargetSha)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<GitReference>)group.ToArray());
            _cursor = _reader.OpenHistory(Path, OptionsFor(Scope));
            Problem = null;
            if (Refs.References.Any(reference => reference.Kind == GitReferenceKind.Tag))
            {
                _ = RefreshRemoteTagsAsync();
            }
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            Refs = GitRefs.Empty;
            _labels = new Dictionary<string, IReadOnlyList<GitReference>>();
            Problem = ex.Message;
            IsComplete = true;
            Publish();
            return;
        }

        ReadPage(Math.Max(count, PageSize));
        ReadWorkingChanges(readMessage: false);
        if (selected is not null)
        {
            Select(selected);
        }
        else if (Stashes.FirstOrDefault(stash => stash.Sha == selectedStash) is { } stillThere)
        {
            SelectStash(stillThere);
        }
    }

    private void ReadPage(int count)
    {
        try
        {
            IReadOnlyList<CommitInfo> commits = _cursor!.ReadNext(count);
            foreach (GitGraphRow row in _layout.Append(commits))
            {
                _rows.Add(row);
                LaneCount = Math.Max(LaneCount, row.LaneCount);
            }

            IsComplete = _cursor.IsComplete;
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            Problem = ex.Message;
            IsComplete = true;
        }

        Publish();
    }

    private void SelectStash(GitStashEntry stash)
    {
        SelectedStash = stash;
        SelectedChanges = null;
        SelectedChangesProblem = null;
        Changed?.Invoke();
        try
        {
            SelectedChanges = _reader.ReadCommitChanges(Path, stash.Sha);
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            SelectedChangesProblem = ex.Message;
        }
    }

    private void Select(string? sha)
    {
        SelectedStash = null;
        Selected = sha is null ? null : _rows.Find(row => row.Commit.Sha == sha);
        SelectedChanges = null;
        SelectedChangesProblem = null;
        Changed?.Invoke();
        if (Selected is null)
        {
            return;
        }

        try
        {
            SelectedChanges = _reader.ReadCommitChanges(Path, Selected.Commit.Sha);
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            SelectedChangesProblem = ex.Message;
        }
    }

    /// <summary>
    /// Whether the refs read now are the ones the graph shows. Refs that can't be read count as changed, so reading the
    /// graph again says why.
    /// </summary>
    private bool RefsUnchanged()
    {
        try
        {
            return _reader.ReadRefs(Path).Equals(Refs);
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            return false;
        }
    }

    private HistoryOptions OptionsFor(GitGraphScope scope) => scope switch
    {
        GitGraphScope.Everything => new HistoryOptions { AllRefs = true },
        _ when SubmodulePath is not null => new HistoryOptions { StartingPoints = ["HEAD"], IncludeUpstreams = true },
        _ => new HistoryOptions
        {
            StartingPoints = ["HEAD", Repository.Branch, Repository.MergeTarget],
            IncludeUpstreams = true,
        },
    };

    /// <summary>
    /// Runs an operation on a background thread, after the one before it, and raises Changed when it's done. Once the
    /// graph is closed, it does nothing, since the view may still ask for a page as it goes.
    /// </summary>
    private async Task RunAsync(Action operation)
    {
        if (_disposed)
        {
            return;
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            IsLoading = true;
            await Task.Run(operation).ConfigureAwait(false);
        }
        finally
        {
            IsLoading = false;
            if (_disposed)
            {
                CloseCursor();
            }

            _gate.Release();
        }

        if (!_disposed)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Shares what's been read with the UI. The row list is copied, so a later page doesn't change it as it's shown.
    /// </summary>
    private void Publish() => Rows = [.. _rows];

    private void CloseCursor()
    {
        _cursor?.Dispose();
        _cursor = null;
    }

    private static bool IsReadError(Exception ex) =>
        ex is GitException or LibGit2SharpException or IOException or UnauthorizedAccessException;
}
