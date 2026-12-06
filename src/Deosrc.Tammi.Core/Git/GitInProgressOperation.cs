namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// A multi-step git operation that has stopped part way, usually for conflicts, and is waiting to be finished or aborted.
/// </summary>
public enum GitInProgressOperation
{
    /// <summary>Nothing is in progress.</summary>
    None,

    /// <summary>A merge has stopped (<c>MERGE_HEAD</c> exists).</summary>
    Merge,

    /// <summary>A rebase has stopped.</summary>
    Rebase,

    /// <summary>A cherry-pick has stopped.</summary>
    CherryPick,

    /// <summary>A revert has stopped.</summary>
    Revert,
}
