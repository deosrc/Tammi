namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// The names the user gives tabs.
/// </summary>
public static class TabNames
{
    /// <summary>
    /// The longest name a tab can be given.
    /// </summary>
    public const int MaxLength = 100;

    /// <summary>
    /// A name as it's kept: without control characters or surrounding spaces, and no longer than
    /// <see cref="MaxLength"/>.
    /// </summary>
    /// <returns>The name, or <c>null</c> if nothing is left of it.</returns>
    public static string? Normalize(string? name)
    {
        var kept = new string([.. (name ?? "").Where(character => !char.IsControl(character))]).Trim();
        if (kept.Length > MaxLength)
        {
            // Not cut between the two halves of a surrogate pair.
            var length = char.IsHighSurrogate(kept[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
            kept = kept[..length].TrimEnd();
        }

        return kept.Length == 0 ? null : kept;
    }
}
