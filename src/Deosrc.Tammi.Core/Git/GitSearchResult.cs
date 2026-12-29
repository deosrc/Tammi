namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// The commits a search found, from <see cref="IGitRepositoryReader.SearchHistory"/>.
/// </summary>
/// <param name="Shas">The matching commits' full ids, newest first in the order of the history.</param>
/// <param name="IsOutsideOptions">
/// Whether the matches were found only by searching every branch and tag, so the history asked for doesn't show them all.
/// </param>
public sealed record GitSearchResult(IReadOnlyList<string> Shas, bool IsOutsideOptions)
{
    /// <summary>
    /// A search that found nothing.
    /// </summary>
    public static GitSearchResult None { get; } = new([], false);
}
