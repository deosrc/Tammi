namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// How an existing local branch compares with the remote-tracking branch of the same name.
/// </summary>
public enum LocalBranchRelation
{
    /// <summary>There's no local branch of that name.</summary>
    NoLocalBranch,

    /// <summary>The local branch is on the same commit.</summary>
    Same,

    /// <summary>The local branch is behind: the remote branch has commits it lacks, and it has none the remote lacks.</summary>
    Behind,

    /// <summary>The local branch is ahead: it has commits the remote branch lacks, and the remote has none it lacks.</summary>
    Ahead,

    /// <summary>Each has commits the other lacks.</summary>
    Diverged,
}
