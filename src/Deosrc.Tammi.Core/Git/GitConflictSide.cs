namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Which side of a conflict to keep when resolving a file.
/// </summary>
public enum GitConflictSide
{
    /// <summary>The checked-out branch's version. During a rebase this is the branch being rebased onto.</summary>
    Ours,

    /// <summary>The version being merged in. During a rebase this is the commit being replayed.</summary>
    Theirs,
}
