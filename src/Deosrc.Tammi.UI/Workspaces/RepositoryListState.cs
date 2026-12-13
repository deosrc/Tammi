using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.UI.Workspaces;

/// <summary>
/// The Repositories page's rows (the Repository Catalogue's Local and Remote-only Repositories) and name filter. They're kept here, not in the page, so coming back to the tab shows
/// what was read last time, filtered as it was, straight away. The rows are read again when the user refreshes them or
/// the catalogue is scanned again.
/// </summary>
public sealed class RepositoryListState : IDisposable
{
    private const int MaxParallelReads = 4;

    private readonly IRepositoryCatalogue _catalogue;
    private readonly IGitRepositoryReader _reader;
    private readonly IWorkspaceStore _workspaces;
    private readonly Lock _lock = new();
    private bool _started;
    private IReadOnlyDictionary<string, string> _integrationNames = new Dictionary<string, string>();

    public RepositoryListState(IRepositoryCatalogue catalogue, IGitRepositoryReader reader, IWorkspaceStore workspaces)
    {
        _catalogue = catalogue;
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
    /// Whether the rows are being read.
    /// </summary>
    public bool IsLoading { get; private set; }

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
    /// Reads every repository's state again, with the catalogue as it is, or scanned again first. The rows already
    /// read stay until their new state arrives. Does nothing while the rows are being read.
    /// </summary>
    public async Task RefreshAsync(bool rescan = false)
    {
        lock (_lock)
        {
            if (IsLoading)
            {
                return;
            }

            IsLoading = true;
            _started = true;
        }

        try
        {
            var snapshot = rescan ? await _catalogue.RescanAsync() : await _catalogue.GetAsync();
            var listings = await _workspaces.ListAsync();
            var previous = Rows.ToDictionary(row => row.Key);
            Rows =
            [
                .. snapshot.Repositories
                    .Select(repository =>
                    {
                        var integrations = snapshot.IntegrationNamesOf(repository.IntegrationRepositories);
                        return previous.TryGetValue(repository.Path, out var old) && !old.IsRemoteOnly
                            ? old with { Repository = repository, Integrations = integrations }
                            : new RepositoryListRow { Repository = repository, Integrations = integrations };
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
            _integrationNames = snapshot.IntegrationNames;
            Changed?.Invoke();

            await Parallel.ForEachAsync(
                snapshot.Repositories,
                new ParallelOptions { MaxDegreeOfParallelism = MaxParallelReads },
                async (repository, _) =>
                {
                    var read = await ReadAsync(repository, listings);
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

                    Changed?.Invoke();
                });
        }
        finally
        {
            IsLoading = false;
            Changed?.Invoke();
        }
    }

    private void OnCatalogueChanged()
    {
        if (_started && !_catalogue.IsScanning)
        {
            _ = RefreshAsync();
        }
    }

    private async Task<(RepositoryStatus? Status, int WorkspaceCount, string? Problem)> ReadAsync(CatalogueRepository repository, IReadOnlyList<WorkspaceListing> listings)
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
