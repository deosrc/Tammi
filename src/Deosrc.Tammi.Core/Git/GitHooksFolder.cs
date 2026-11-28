namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Where git looks for a repository's hooks.
/// </summary>
/// <param name="Path">The full path of the folder. It may not exist yet.</param>
/// <param name="ConfiguredPath">
/// The <c>core.hooksPath</c> config value that chose the folder, as written, or <see langword="null"/> when the folder is
/// the repository's own (<c>.git/hooks</c>), which every worktree of the repository shares.
/// </param>
public sealed record GitHooksFolder(string Path, string? ConfiguredPath)
{
    /// <summary>
    /// Whether <c>core.hooksPath</c> chose the folder, rather than it being the repository's own.
    /// </summary>
    public bool IsConfigured => ConfiguredPath is not null;
}
