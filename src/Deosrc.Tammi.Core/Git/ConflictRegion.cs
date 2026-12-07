namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// A run of changed rows in a conflicted file's <see cref="ConflictRow"/>s: a part of the file that can be taken
/// from ours, from theirs or from both.
/// </summary>
/// <param name="Index">The region's position among the file's regions, from 0.</param>
/// <param name="Base">The region's lines in the common ancestor. Empty when both sides inserted lines here.</param>
/// <param name="Ours">The region's lines in ours.</param>
/// <param name="Theirs">The region's lines in theirs.</param>
public sealed record ConflictRegion(int Index, IReadOnlyList<string> Base, IReadOnlyList<string> Ours, IReadOnlyList<string> Theirs)
{
    /// <summary>
    /// Whether ours changed this region.
    /// </summary>
    public bool OursChanged => !Ours.SequenceEqual(Base);

    /// <summary>
    /// Whether theirs changed this region.
    /// </summary>
    public bool TheirsChanged => !Theirs.SequenceEqual(Base);

    /// <summary>
    /// Whether the sides changed the region differently, so it can't be settled without a choice.
    /// </summary>
    public bool IsConflict => OursChanged && TheirsChanged && !Ours.SequenceEqual(Theirs);

    /// <summary>
    /// The choice that needs no decision, or <see langword="null"/> for a <see cref="IsConflict"/>: the side that
    /// changed the region, or both when they made the same change.
    /// </summary>
    public ConflictChoice? DefaultChoice =>
        IsConflict ? null
        : OursChanged && TheirsChanged ? ConflictChoice.Both
        : OursChanged ? ConflictChoice.Ours
        : TheirsChanged ? ConflictChoice.Theirs
        : ConflictChoice.None;

    /// <summary>
    /// The region's lines in the resolved file.
    /// </summary>
    public IReadOnlyList<string> Apply(ConflictChoice choice) => choice switch
    {
        ConflictChoice.Ours => Ours,
        ConflictChoice.Theirs => Theirs,
        // A side that left the region as it was adds nothing, and the same change twice is one change.
        ConflictChoice.Both => !TheirsChanged || Ours.SequenceEqual(Theirs) ? Ours
            : !OursChanged ? Theirs
            : [.. Ours, .. Theirs],
        _ => Base,
    };
}
