namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// What deleting an orphaned folder removes, with the git work that would be lost.
/// </summary>
/// <param name="Path">The folder's full path.</param>
public sealed record OrphanedFolderPlan(string Path)
{
    /// <summary>
    /// The git worktrees found: the folder itself, or folders directly in it. Each is removed from its repository.
    /// </summary>
    public IReadOnlyList<WorktreeToDelete> Worktrees { get; init; } = [];

    /// <summary>
    /// The paths of the git repositories cloned here: the folder itself, or folders directly in it. Their branches and
    /// stashes are lost with them.
    /// </summary>
    public IReadOnlyList<string> Clones { get; init; } = [];

    /// <summary>
    /// The names of the entries directly in the folder when it was checked. Deleting stops if there are new ones.
    /// </summary>
    public IReadOnlyList<string> Entries { get; init; } = [];

    /// <summary>
    /// Whether deleting the folder is known to risk git work: a clone, or a worktree with changes or one that couldn't
    /// be checked.
    /// </summary>
    public bool CouldLoseWork => Clones.Count > 0 || Worktrees.Any(worktree => worktree.NeedsConfirmation);
}
