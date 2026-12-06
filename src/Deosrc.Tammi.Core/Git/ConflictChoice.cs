namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Which sides' versions of a <see cref="ConflictRegion"/> go in the resolved file.
/// </summary>
[Flags]
public enum ConflictChoice
{
    /// <summary>Neither: the lines are as they were in the common ancestor.</summary>
    None = 0,

    /// <summary>Ours: the checked-out branch's version.</summary>
    Ours = 1,

    /// <summary>Theirs: the version being merged in.</summary>
    Theirs = 2,

    /// <summary>Both, ours first.</summary>
    Both = Ours | Theirs,
}
