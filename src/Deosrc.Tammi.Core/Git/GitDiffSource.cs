namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Which two states of a repository a file diff compares.
/// </summary>
public enum GitDiffSource
{
    /// <summary>The index and the working directory: a file's unstaged changes. Untracked files show as added.</summary>
    Unstaged,

    /// <summary>HEAD and the index: a file's staged changes.</summary>
    Staged,

    /// <summary>A commit and its first parent (or nothing, for a commit with no parents).</summary>
    Commit,

    /// <summary>
    /// A conflicted file's common ancestor and the checked-out branch's version of it: what "ours" changed.
    /// </summary>
    ConflictOurs,

    /// <summary>
    /// A conflicted file's common ancestor and the version being merged in: what "theirs" changed.
    /// </summary>
    ConflictTheirs,

    /// <summary>
    /// Both <see cref="ConflictOurs"/> and <see cref="ConflictTheirs"/> of a conflicted file, to show side by side.
    /// Only <see cref="Workspaces.WorkspaceGitGraph"/> reads it, as two diffs.
    /// </summary>
    ConflictSides,
}
