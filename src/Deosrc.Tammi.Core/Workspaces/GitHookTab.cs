using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// A tab that edits one of a repository's local hooks. It keeps the script being edited, so changes that aren't saved
/// survive switching to another tab. Open, save and close it with <see cref="GitHookTabs"/>.
/// </summary>
public sealed class GitHookTab : IMainAreaTab
{
    internal GitHookTab(string workspaceId, GitHooksFolder folder, GitHookKind kind)
    {
        WorkspaceId = workspaceId;
        Folder = folder;
        Kind = kind;
        StartOrder = MainAreaTabOrder.Next();
    }

    /// <inheritdoc />
    public string WorkspaceId { get; }

    /// <summary>
    /// The hooks folder the hook is in.
    /// </summary>
    public GitHooksFolder Folder { get; }

    /// <summary>
    /// Which hook it edits.
    /// </summary>
    public GitHookKind Kind { get; }

    /// <summary>
    /// The hook's file.
    /// </summary>
    public string Path => System.IO.Path.Combine(Folder.Path, Kind.Name);

    /// <summary>
    /// The tab's name, e.g. <c>Hook: post-checkout</c>.
    /// </summary>
    public string Name => $"Hook: {Kind.Name}";

    /// <inheritdoc />
    public long StartOrder { get; }

    /// <summary>
    /// Whether the hook has been read (or found to be new) since the tab opened.
    /// </summary>
    public bool IsLoaded { get; internal set; }

    /// <summary>
    /// The hook as it's saved, or <see langword="null"/> if it isn't: it's new, or has been deleted.
    /// </summary>
    public GitHook? Hook { get; internal set; }

    /// <summary>
    /// The script as it was last read or saved. A new hook's starts as <see cref="GitHooks.NewScript"/>.
    /// </summary>
    public string SavedScript { get; internal set; } = "";

    /// <summary>
    /// The script in the editor.
    /// </summary>
    public string Script { get; set; } = "";

    /// <summary>
    /// Whether the hook needs saving: it's new, or the script has changed since it was read or saved. Line endings
    /// don't count, as they're saved as line feeds.
    /// </summary>
    public bool HasChanges => Hook is null || Script.ReplaceLineEndings("\n") != SavedScript.ReplaceLineEndings("\n");
}
