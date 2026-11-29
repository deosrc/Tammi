namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// The New Repository Tool tabs open in every workspace, or repository's tab: at most one each. Like terminals, they
/// stay open when a workspace's tab closes, so it shows them again when it reopens, with what was written in them.
/// </summary>
public sealed class NewRepositoryToolTabs
{
    private readonly Lock _lock = new();
    private readonly List<NewRepositoryToolTab> _tabs = [];

    /// <summary>
    /// Raised with a workspace's ID when its New Repository Tool tab opens or closes. It can be raised on a background
    /// thread.
    /// </summary>
    public event Action<string>? Changed;

    /// <summary>
    /// A workspace's New Repository Tool tab, as a list of zero or one.
    /// </summary>
    public IReadOnlyList<NewRepositoryToolTab> For(string workspaceId)
    {
        lock (_lock)
        {
            return _tabs.Where(tab => tab.WorkspaceId == workspaceId).ToArray();
        }
    }

    /// <summary>
    /// Opens a workspace's New Repository Tool tab. If it's already open, returns that tab instead.
    /// </summary>
    public NewRepositoryToolTab Open(string workspaceId)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        NewRepositoryToolTab tab;
        lock (_lock)
        {
            if (_tabs.Find(open => open.WorkspaceId == workspaceId) is { } existing)
            {
                return existing;
            }

            tab = new NewRepositoryToolTab(workspaceId);
            _tabs.Add(tab);
        }

        Changed?.Invoke(workspaceId);
        return tab;
    }

    /// <summary>
    /// Closes a New Repository Tool tab. Closing one that's already closed does nothing.
    /// </summary>
    public void Close(NewRepositoryToolTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        lock (_lock)
        {
            if (!_tabs.Remove(tab))
            {
                return;
            }
        }

        Changed?.Invoke(tab.WorkspaceId);
    }

    /// <summary>
    /// Closes a workspace's New Repository Tool tab, e.g. before it's deleted.
    /// </summary>
    public void CloseAll(string workspaceId)
    {
        foreach (var tab in For(workspaceId))
        {
            Close(tab);
        }
    }
}
