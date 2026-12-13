using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.UI.Workspaces;

/// <summary>
/// The Repositories page's rows (the Repository Catalogue's Local and Remote-only Repositories) and name filter. They're
/// kept here, not in the page, so coming back to the tab shows what was read last time, filtered as it was, straight
/// away. The rows are read again when the user refreshes them or the catalogue is scanned again.
/// </summary>
/// <remarks>
/// Rows are shown as soon as the catalogue has them: the Local Repositories once the local sources are scanned (each
/// with its git status when that's read), then the integrations' repositories as each integration is read.
/// </remarks>
public sealed class RepositoryListState : IDisposable
{
    private const int MaxParallelReads = 4;

    private readonly IRepositoryCatalogue _catalogue;
    private readonly RepositoryCloner _cloner;
    private readonly ISettingsStore _settings;
    private readonly IGitRepositoryReader _reader;
    private readonly IWorkspaceStore _workspaces;
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _readSlots = new(MaxParallelReads, MaxParallelReads);

    // The Local Repositories whose status the latest refresh has read or is reading, by path.
    private readonly HashSet<string> _requested = new(StringComparer.Ordinal);
    private readonly List<Task> _reads = [];
    private Task<IReadOnlyList<WorkspaceListing>> _listings = Task.FromResult<IReadOnlyList<WorkspaceListing>>([]);
    private bool _started;
    private bool _refreshing;
    private int _pendingReads;
    private IReadOnlyDictionary<string, string> _integrationNames = new Dictionary<string, string>();

    public RepositoryListState(
        IRepositoryCatalogue catalogue,
        IGitRepositoryReader reader,
        IWorkspaceStore workspaces,
        RepositoryCloner cloner,
        ISettingsStore settings)
    {
        _catalogue = catalogue;
        _cloner = cloner;
        _settings = settings;
        _reader = reader;
        _workspaces = workspaces;
        _catalogue.Changed += OnCatalogueChanged;
    }

    /// <summary>
    /// The rows, sorted by name. Empty until the first read starts.
    /// </summary>
    public IReadOnlyList<RepositoryListRow> Rows { get; private set; } = [];

    /// <summary>
    /// The integrations whose repositories couldn't be read in the latest scan, so they're left out of the rows.
    /// </summary>
    public IReadOnlyList<CatalogueProblem> Problems { get; private set; } = [];

    /// <summary>
    /// The names of the integrations still being read, so their repositories aren't all in the rows yet.
    /// </summary>
    public IReadOnlyList<string> PendingIntegrations { get; private set; } = [];

    /// <summary>
    /// The text the Repositories page's name filter holds, kept here so it's still there when the user comes back to
    /// the tab.
    /// </summary>
    public string Filter { get; set; } = "";

    /// <summary>
    /// Whether the Repositories page lists the Remote-only Repositories as well as the Local ones. Off until the user
    /// turns it on, and kept here, like <see cref="Filter"/>, so it's still set when the user comes back to the tab.
    /// </summary>
    public bool IncludeRemoteOnly { get; set; }

    /// <summary>
    /// The clone of a Remote-only Repository the Repositories page shows instead of the list, or the one just made, or
    /// <see langword="null"/>. It's kept here, so a clone carries on while the user is on another tab.
    /// </summary>
    public RepositoryCloneSession? CloneSession { get; private set; }

    /// <summary>
    /// Starts choosing how to clone <paramref name="repository"/>, unless a clone is running.
    /// </summary>
    public void StartClone(RemoteOnlyRepository repository)
    {
        if (CloneSession is { IsCloning: true })
        {
            return;
        }

        CloneSession = new RepositoryCloneSession(repository, _settings.Current.Git, _cloner);
        Changed?.Invoke();
    }

    /// <summary>
    /// Closes the clone's form, or its result, unless the clone is running.
    /// </summary>
    public void CloseClone()
    {
        if (CloneSession is { IsCloning: true })
        {
            return;
        }

        CloneSession = null;
        Changed?.Invoke();
    }

    /// <summary>
    /// Whether anything is still being gathered: the catalogue is being scanned (its local sources or its
    /// integrations), or repositories' git status is being read.
    /// </summary>
    public bool IsLoading => _refreshing || _catalogue.IsScanning || Volatile.Read(ref _pendingReads) > 0;

    /// <summary>
    /// Raised when the rows change. It can be raised on any thread.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// The name of the integration with the ID <paramref name="id"/> as of the latest scan, or the ID if it wasn't read.
    /// </summary>
    public string IntegrationNameOf(string id) => _integrationNames.GetValueOrDefault(id) ?? id;

    public void Dispose() => _catalogue.Changed -= OnCatalogueChanged;

    /// <summary>
    /// Reads the rows if that hasn't been done yet.
    /// </summary>
    public Task EnsureLoadedAsync() => _started ? Task.CompletedTask : RefreshAsync();

    /// <summary>
    /// Scans the catalogue again, then reads every repository's state again. The rows already read stay until their
    /// new state arrives.
    /// </summary>
    public Task RescanAndRefreshAsync() => RefreshAsync(rescan: true);

    /// <summary>
    /// Reads every repository's state again, with the catalogue as it is, or scanned again first. Rows are shown, and
    /// their state read, as the catalogue finds them, and the rows already read stay until their new state arrives.
    /// Does nothing while a refresh is running.
    /// </summary>
    public async Task RefreshAsync(bool rescan = false)
    {
        lock (_lock)
        {
            if (_refreshing)
            {
                return;
            }

            _refreshing = true;
            _started = true;
            _requested.Clear();
            _listings = _workspaces.ListAsync();
        }

        Changed?.Invoke();
        try
        {
            var scan = rescan ? _catalogue.RescanAsync() : _catalogue.GetAsync();
            if (!scan.IsCompleted)
            {
                // Show the catalogue as it is while it's scanned; its updates arrive through Changed.
                Apply(_catalogue.Current);
            }

            Apply(await scan);
            await WaitForReadsAsync();
        }
        finally
        {
            lock (_lock)
            {
                _refreshing = false;
            }

            Changed?.Invoke();
        }
    }

    private void OnCatalogueChanged()
    {
        if (!_started)
        {
            return;
        }

        if (_catalogue.IsScanning)
        {
            // The local sources are scanned or an integration was read: show what's there so far.
            Apply(_catalogue.Current);
        }
        else if (!_refreshing)
        {
            // A scan the page didn't ask for (e.g. the settings changed) finished: read everything again.
            _ = RefreshAsync();
        }
        else
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Shows <paramref name="snapshot"/>'s repositories, keeping the state already read, and starts reading the state of
    /// the Local Repositories this refresh hasn't read yet.
    /// </summary>
    private void Apply(RepositoryCatalogueSnapshot snapshot)
    {
        lock (_lock)
        {
            bool pending = !snapshot.IsComplete;
            var previous = Rows.ToDictionary(row => row.Key);
            Rows =
            [
                .. snapshot.Repositories
                    .Select(repository =>
                    {
                        var integrations = snapshot.IntegrationNamesOf(repository.IntegrationRepositories);
                        return previous.TryGetValue(repository.Path, out var old) && !old.IsRemoteOnly
                            ? old with { Repository = repository, Integrations = integrations, IntegrationsPending = pending }
                            : new RepositoryListRow
                            {
                                Repository = repository, Integrations = integrations, IntegrationsPending = pending,
                            };
                    })
                    .Concat(snapshot.RemoteOnlyRepositories.Select(repository => new RepositoryListRow
                    {
                        RemoteOnly = repository,
                        Integrations = snapshot.IntegrationNamesOf(repository.IntegrationRepositories),
                        IsLoaded = true,
                    }))
                    .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(row => row.IsRemoteOnly),
            ];
            Problems = [.. snapshot.Problems.Where(problem => problem.IntegrationId is not null)];
            PendingIntegrations = snapshot.PendingIntegrations;
            _integrationNames = snapshot.IntegrationNames;

            foreach (CatalogueRepository repository in snapshot.Repositories)
            {
                if (_requested.Add(repository.Path))
                {
                    Interlocked.Increment(ref _pendingReads);
                    _reads.Add(ReadAndShowAsync(repository, _listings));
                }
            }
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Waits for the state reads started so far, and any they're joined by while waiting.
    /// </summary>
    private async Task WaitForReadsAsync()
    {
        while (true)
        {
            Task[] reads;
            lock (_lock)
            {
                _reads.RemoveAll(read => read.IsCompleted);
                if (_reads.Count == 0)
                {
                    return;
                }

                reads = [.. _reads];
            }

            await Task.WhenAll(reads);
        }
    }

    private async Task ReadAndShowAsync(
        CatalogueRepository repository,
        Task<IReadOnlyList<WorkspaceListing>> listings)
    {
        await _readSlots.WaitAsync();
        try
        {
            var read = await ReadAsync(repository, await listings);
            lock (_lock)
            {
                Rows =
                [
                    .. Rows.Select(existing => existing.Repository?.Path == repository.Path
                        ? existing with
                        {
                            IsLoaded = true,
                            Status = read.Status,
                            WorkspaceCount = read.WorkspaceCount,
                            Problem = read.Problem,
                        }
                        : existing),
                ];
            }
        }
        finally
        {
            _readSlots.Release();
            Interlocked.Decrement(ref _pendingReads);
            Changed?.Invoke();
        }
    }

    private async Task<(RepositoryStatus? Status, int WorkspaceCount, string? Problem)> ReadAsync(
        CatalogueRepository repository,
        IReadOnlyList<WorkspaceListing> listings)
    {
        var workspaces = listings.Count(listing => listing.Workspace?.Repositories.Any(
            used => string.Equals(used.LocalRepositoryPath, repository.Path, StringComparison.Ordinal)) == true);
        try
        {
            var status = await Task.Run(() => _reader.ReadStatus(repository.Path));
            return (status, workspaces, null);
        }
        catch (Exception ex) when (ex is GitException or IOException)
        {
            return (null, workspaces, ex.Message);
        }
    }
}
