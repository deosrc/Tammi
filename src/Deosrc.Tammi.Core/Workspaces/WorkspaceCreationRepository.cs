namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// A repository for <see cref="WorkspaceCreator"/> or <see cref="WorkspaceEditor"/> to add to a workspace: a Workspace
/// Worktree of a Local Repository, or a full clone in the Workspace Folder (see <see cref="CloneUrl"/>).
/// </summary>
/// <param name="FolderName">The worktree's folder in the Workspace Folder. It is a single folder name, not a path.</param>
/// <param name="LocalRepositoryPath">The Local Repository's full path. Ignored for a clone.</param>
/// <param name="MergeTarget">
/// What a new branch starts from, e.g. <c>origin/main</c>. For an existing branch it's what the branch is compared to
/// to tell when it's merged.
/// </param>
/// <param name="Remote">
/// The remote to fetch before creating the branch, or <see langword="null"/> if the repository has none.
/// </param>
public sealed record WorkspaceCreationRepository(
    string FolderName,
    string LocalRepositoryPath,
    string MergeTarget,
    string? Remote,
    string? BranchName = null)
{
    /// <summary>
    /// The repository's branch, or <see langword="null"/> to use the workspace's branch name. A branch that already
    /// exists (a local branch, or one on <see cref="Remote"/>) is checked out as it is, and any other is created.
    /// </summary>
    public string? BranchName { get; init; } = BranchName;

    /// <summary>
    /// The URL to clone the repository from into the Workspace Folder, at <see cref="FolderName"/>, or
    /// <see langword="null"/> for a Workspace Worktree of the Local Repository. The clone's remote is <c>origin</c>, and
    /// its <see cref="MergeTarget"/> must be one of the remote's branches, e.g. <c>origin/main</c>.
    /// </summary>
    public string? CloneUrl { get; init; }

    /// <summary>
    /// Whether the repository is cloned into the Workspace Folder, rather than added as a Workspace Worktree.
    /// </summary>
    public bool IsClone => CloneUrl is not null;

    /// <summary>
    /// The branch to use: <see cref="BranchName"/> if it's set, otherwise <paramref name="defaultBranch"/>.
    /// </summary>
    public string GetBranch(string defaultBranch) =>
        BranchName is null ? defaultBranch : BranchName.Trim();
}
