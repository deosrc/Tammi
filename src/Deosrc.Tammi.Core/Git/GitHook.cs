namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// A hook that's in a repository's hooks folder.
/// </summary>
/// <param name="Kind">Which hook it is.</param>
/// <param name="Path">The hook's file.</param>
/// <param name="IsExecutable">
/// Whether git can run it. Git skips a hook whose file isn't executable, except on Windows, where every file is.
/// </param>
public sealed record GitHook(GitHookKind Kind, string Path, bool IsExecutable)
{
    /// <summary>
    /// The hook's name.
    /// </summary>
    public string Name => Kind.Name;
}
