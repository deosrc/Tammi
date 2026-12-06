namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// A hook git runs: one of the names git looks for in a repository's hooks folder.
/// </summary>
/// <param name="Name">The hook's name, which is its file name (e.g. <c>pre-commit</c>).</param>
/// <param name="Description">When git runs it, in a few words.</param>
public sealed record GitHookKind(string Name, string Description);
