namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// The whole text of a file in each of the two states a diff compares, from
/// <see cref="IGitRepositoryReader.ReadVersions"/>.
/// </summary>
/// <param name="Old">The text before the change. Empty if the file wasn't there.</param>
/// <param name="New">The text after the change. Empty if the file isn't there.</param>
/// <param name="IsTooLarge">Whether either version is too large to show, so neither text was read.</param>
public sealed record FileVersions(string Old, string New, bool IsTooLarge = false)
{
    /// <summary>
    /// The largest version of a file, in bytes, that's read to be shown.
    /// </summary>
    public const long MaxBytes = 5 * 1024 * 1024;
}
