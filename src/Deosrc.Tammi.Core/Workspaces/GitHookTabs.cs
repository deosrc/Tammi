using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// The hook editors open in every repository's tab: at most one for each hook. Like terminals, they stay open when the
/// tab is left, and aren't kept when Tammi closes.
/// </summary>
/// <param name="hooks">Reads and writes the hooks.</param>
public sealed class GitHookTabs(IGitHooks hooks)
{
    private readonly Lock _lock = new();
    private readonly List<GitHookTab> _tabs = [];

    /// <summary>
    /// Raised with a workspace's ID when one of its hook tabs opens or closes. It can be raised on a background thread.
    /// </summary>
    public event Action<string>? Changed;

    /// <summary>
    /// Raised with a hooks folder's path when a hook in it is saved, made executable or deleted.
    /// </summary>
    public event Action<string>? HooksChanged;

    /// <summary>
    /// A workspace's hook tabs, in the order they were opened.
    /// </summary>
    public IReadOnlyList<GitHookTab> For(string workspaceId)
    {
        lock (_lock)
        {
            return _tabs.Where(tab => tab.WorkspaceId == workspaceId).ToArray();
        }
    }

    /// <summary>
    /// Opens a hook's tab. If it's already open, returns that tab instead. Nothing is read until it's loaded.
    /// </summary>
    /// <param name="workspaceId">The workspace (or standalone repository) whose tab it's in.</param>
    /// <param name="folder">The hooks folder.</param>
    /// <param name="name">The hook's name.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> isn't a hook git runs.</exception>
    public GitHookTab Open(string workspaceId, GitHooksFolder folder, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        ArgumentNullException.ThrowIfNull(folder);
        var kind = GitHookKinds.Find(name) ?? throw new ArgumentException($"Git has no hook named \"{name}\".", nameof(name));
        GitHookTab tab;
        lock (_lock)
        {
            if (_tabs.Find(open => open.WorkspaceId == workspaceId && open.Path == Path.Combine(folder.Path, kind.Name)) is { } existing)
            {
                return existing;
            }

            tab = new GitHookTab(workspaceId, folder, kind);
            _tabs.Add(tab);
        }

        Changed?.Invoke(workspaceId);
        return tab;
    }

    /// <summary>
    /// Reads a tab's hook into its editor, unless it's been read already. A hook that doesn't exist starts as a new
    /// script.
    /// </summary>
    /// <exception cref="IOException">The hook couldn't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The hook couldn't be read.</exception>
    public void Load(GitHookTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (!tab.IsLoaded)
        {
            Reload(tab);
        }
    }

    /// <summary>
    /// Reads a tab's hook again, dropping the changes in its editor.
    /// </summary>
    /// <exception cref="IOException">The hook couldn't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The hook couldn't be read.</exception>
    public void Reload(GitHookTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        var hook = hooks.List(tab.Folder.Path).FirstOrDefault(found => found.Kind == tab.Kind);
        var script = hook is null ? GitHooks.NewScript(tab.Kind.Name) : hooks.Read(tab.Folder.Path, tab.Kind.Name);
        tab.Hook = hook;
        tab.SavedScript = script;
        tab.Script = script;
        tab.IsLoaded = true;
    }

    /// <summary>
    /// Saves the script in a tab's editor, creating the hook if it's new, and makes it executable.
    /// </summary>
    /// <exception cref="IOException">The hook couldn't be saved.</exception>
    /// <exception cref="UnauthorizedAccessException">The hook couldn't be saved.</exception>
    public void Save(GitHookTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        var script = tab.Script;
        tab.Hook = hooks.Write(tab.Folder.Path, tab.Kind.Name, script);
        tab.SavedScript = script.ReplaceLineEndings("\n");
        tab.IsLoaded = true;
        HooksChanged?.Invoke(tab.Folder.Path);
    }

    /// <summary>
    /// Makes a tab's hook executable, so git runs it.
    /// </summary>
    /// <exception cref="IOException">The hook couldn't be changed.</exception>
    /// <exception cref="UnauthorizedAccessException">The hook couldn't be changed.</exception>
    public void MakeExecutable(GitHookTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        tab.Hook = hooks.MakeExecutable(tab.Folder.Path, tab.Kind.Name);
        HooksChanged?.Invoke(tab.Folder.Path);
    }

    /// <summary>
    /// Deletes a tab's hook, and closes the tab.
    /// </summary>
    /// <exception cref="IOException">The hook couldn't be deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">The hook couldn't be deleted.</exception>
    public void Delete(GitHookTab tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        hooks.Delete(tab.Folder.Path, tab.Kind.Name);
        tab.Hook = null;
        HooksChanged?.Invoke(tab.Folder.Path);
        Close(tab);
    }

    /// <summary>
    /// Closes a hook's tab, dropping changes that aren't saved. Closing one that's already closed does nothing.
    /// </summary>
    public void Close(GitHookTab tab)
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
    /// Closes all of a workspace's hook tabs, e.g. when the repository's tab closes.
    /// </summary>
    public void CloseAll(string workspaceId)
    {
        foreach (var tab in For(workspaceId))
        {
            Close(tab);
        }
    }
}
