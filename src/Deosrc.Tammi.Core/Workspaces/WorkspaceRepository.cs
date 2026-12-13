namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// A repository in a workspace: a Workspace Worktree of a Local Repository on the workspace's branch, or a full clone of
/// a Remote-only Repository in the Workspace Folder (see <see cref="CloneUrl"/>).
/// </summary>
/// <param name="FolderName">
/// The worktree's (or clone's) folder in the Workspace Folder, e.g. <c>api</c> or <c>acme-api</c>. It is a single folder
/// name, not a path.
/// </param>
/// <param name="LocalRepositoryPath">
/// The full path of the Local Repository the worktree was created from. For a clone in the workspace, it's the clone
/// itself, <c>&lt;Workspace Folder&gt;/&lt;folder name&gt;</c>.
/// </param>
/// <param name="Branch">The worktree's branch, created for the workspace.</param>
/// <param name="MergeTarget">
/// What <paramref name="Branch"/> was created from, e.g. <c>origin/main</c>. The branch counts as merged when its tip
/// is reachable from it.
/// </param>
public sealed record WorkspaceRepository(string FolderName, string LocalRepositoryPath, string Branch, string MergeTarget)
{
    /// <summary>
    /// The URL a clone in the workspace was cloned from, or <see langword="null"/> for a Workspace Worktree.
    /// </summary>
    /// <remarks>
    /// A clone in the workspace belongs to that workspace only: it isn't in the Repository Catalogue, and it's deleted,
    /// with its branches, when the workspace is.
    /// </remarks>
    public string? CloneUrl { get; init; }

    /// <summary>
    /// Whether the repository is a full clone in the Workspace Folder, rather than a Workspace Worktree.
    /// </summary>
    public bool IsClone => CloneUrl is not null;
}
