namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// The branches of a repository that hasn't been cloned, as its remote lists them (see
/// <see cref="IGitWorktreeService.ListRemoteBranchesAsync"/>).
/// </summary>
/// <param name="DefaultBranch">The remote's default branch, e.g. <c>main</c>, or <see langword="null"/> if it has none.</param>
/// <param name="Branches">The branch names, e.g. <c>main</c> and <c>feature/login</c>, in name order.</param>
public sealed record RemoteBranchList(string? DefaultBranch, IReadOnlyList<string> Branches);
