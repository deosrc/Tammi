using Deosrc.Tammi.Core.Tools;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// The repository tool tabs open in every workspace, or repository's tab: at most one New Repository Tool tab each, and
/// one edit tab for each tool. Like terminals, they stay open when a workspace's tab closes, so it shows them again when
/// it reopens, with what was written in them.
/// </summary>
public sealed class RepositoryToolTabs
{
    private readonly Lock _lock = new();
    private readonly List<RepositoryToolTab> _tabs = [];

    /// <summary>
    /// Raised with a workspace's ID when one of its repository tool tabs opens or closes. It can be raised on a
    /// background thread.
    /// </summary>
    public event Action<string>? Changed;

    /// <summary>
    /// A workspace's repository tool tabs, in the order they were opened.
    /// </summary>
    public IReadOnlyList<RepositoryToolTab> For(string workspaceId)
    {
        lock (_lock)
        {
            return _tabs.Where(tab => tab.WorkspaceId == workspaceId).ToArray();
        }
    }

    /// <summary>
    /// Opens a workspace's New Repository Tool tab. If it's already open, returns that tab instead.
    /// </summary>
    public RepositoryToolTab OpenNew(string workspaceId)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        return Open(workspaceId, tab => !tab.IsEdit, () => new RepositoryToolTab(workspaceId));
    }

    /// <summary>
    /// Opens a tab to edit one of a workspace's repository tools. If it's already open, returns that tab instead.
    /// </summary>
    /// <param name="workspaceId">The workspace's ID.</param>
    /// <param name="repositoryFolderName">The folder name of the Workspace Worktree whose file has the tool.</param>
    /// <param name="tool">The tool, as the file has it.</param>
    public RepositoryToolTab OpenEdit(string workspaceId, string repositoryFolderName, RepositoryTool tool)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        ArgumentException.ThrowIfNullOrEmpty(repositoryFolderName);
        ArgumentNullException.ThrowIfNull(tool);
        return Open(
            workspaceId,
            tab => tab.IsEdit && tab.Original!.Equals(tool) && tab.Draft.RepositoryFolderName == repositoryFolderName,
            () => new RepositoryToolTab(workspaceId, repositoryFolderName, tool));
    }

    private RepositoryToolTab Open(string workspaceId, Func<RepositoryToolTab, bool> matches, Func<RepositoryToolTab> create)
    {
        RepositoryToolTab tab;
        lock (_lock)
        {
            if (_tabs.Find(open => open.WorkspaceId == workspaceId && matches(open)) is { } existing)
            {
                return existing;
            }

            tab = create();
            _tabs.Add(tab);
        }

        Changed?.Invoke(workspaceId);
        return tab;
    }

    /// <summary>
    /// Closes a repository tool tab. Closing one that's already closed does nothing.
    /// </summary>
    public void Close(RepositoryToolTab tab)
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
    /// Closes a workspace's repository tool tabs, e.g. before it's deleted.
    /// </summary>
    public void CloseAll(string workspaceId)
    {
        foreach (var tab in For(workspaceId))
        {
            Close(tab);
        }
    }
}
