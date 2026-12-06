namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// A row of the two sides of a conflicted file, from <see cref="ConflictSideAligner"/>.
/// </summary>
/// <param name="BaseNumber">The line's number in the common ancestor, or <see langword="null"/> for lines a side added.</param>
/// <param name="Left">What ours has at this row, or <see langword="null"/> if it has nothing here.</param>
/// <param name="Right">What theirs has at this row, or <see langword="null"/> if it has nothing here.</param>
/// <param name="SkippedLines">For a gap row, how many unchanged lines of the common ancestor neither diff shows.</param>
public sealed record ConflictRow(int? BaseNumber, DiffLine? Left, DiffLine? Right, int SkippedLines = 0)
{
    /// <summary>
    /// Whether this row stands for lines that neither side shows.
    /// </summary>
    public bool IsGap => SkippedLines > 0;
}
