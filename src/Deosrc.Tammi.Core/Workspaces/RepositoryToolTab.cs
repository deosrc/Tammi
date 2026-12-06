using Deosrc.Tammi.Core.Tools;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// A tab of a workspace's Workspace View (or a repository's tab) with a form for a repository tool: a New Repository
/// Tool tab adds one to a repository's <c>.tammi/tools.jsonc</c>, and an edit tab changes one there (see
/// <see cref="RepositoryToolsFileWriter"/>). Open and close it with <see cref="RepositoryToolTabs"/>.
/// </summary>
public sealed class RepositoryToolTab : IMainAreaTab
{
    internal RepositoryToolTab(string workspaceId, string? repositoryFolderName = null, RepositoryTool? original = null)
    {
        WorkspaceId = workspaceId;
        Original = original;
        StartOrder = MainAreaTabOrder.Next();
        Draft = original is null || repositoryFolderName is null
            ? new RepositoryToolDraft()
            : RepositoryToolDraft.From(repositoryFolderName, original);
    }

    /// <inheritdoc />
    public string WorkspaceId { get; }

    /// <summary>
    /// The tool being edited, as its repository's file had it when the tab opened, or <c>null</c> for a new tool. Its
    /// repository is the draft's <see cref="RepositoryToolDraft.RepositoryFolderName"/>, which can't be changed.
    /// </summary>
    public RepositoryTool? Original { get; }

    /// <summary>
    /// Whether the tab edits a tool, rather than adding one.
    /// </summary>
    public bool IsEdit => Original is not null;

    /// <summary>
    /// The tab's name: <c>New Repository Tool</c>, or <c>Edit</c> and the tool's name.
    /// </summary>
    public string Name => Original is null ? "New Repository Tool" : $"Edit {Original.Name}";

    /// <inheritdoc />
    public long StartOrder { get; }

    /// <summary>
    /// The tool being written in the form.
    /// </summary>
    public RepositoryToolDraft Draft { get; }
}
