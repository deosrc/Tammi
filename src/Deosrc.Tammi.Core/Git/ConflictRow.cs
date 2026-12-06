namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// A row of the two sides of a conflicted file, from <see cref="ConflictSideAligner"/>.
/// </summary>
/// <param name="BaseNumber">The line's number in the common ancestor, or <see langword="null"/> for lines a side added.</param>
/// <param name="Left">What ours has at this row, or <see langword="null"/> if it has nothing here.</param>
/// <param name="Right">What theirs has at this row, or <see langword="null"/> if it has nothing here.</param>
/// <param name="SkippedLines">For a gap row, how many unchanged lines of the common ancestor neither diff shows.</param>
/// <param name="Position">
/// The common ancestor's line the row is at: its number, or for lines a side added, the line they come before. For a gap
/// row, the first line it skips.
/// </param>
/// <param name="Region">The part of the file the row belongs to, if either side changed it. See <see cref="ConflictResolver.Regions"/>.</param>
public sealed record ConflictRow(
    int? BaseNumber, DiffLine? Left, DiffLine? Right, int SkippedLines = 0, int Position = 0, int? Region = null)
{
    /// <summary>
    /// Whether this row stands for lines that neither side shows.
    /// </summary>
    public bool IsGap => SkippedLines > 0;
}
