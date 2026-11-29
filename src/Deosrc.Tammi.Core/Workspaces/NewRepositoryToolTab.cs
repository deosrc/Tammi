using Deosrc.Tammi.Core.Tools;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// A tab of a workspace's Workspace View (or a repository's tab) with a form that adds a tool to a repository's
/// <c>.tammi/tools.jsonc</c> (see <see cref="RepositoryToolsFileWriter"/>). Open and close it with
/// <see cref="NewRepositoryToolTabs"/>.
/// </summary>
public sealed class NewRepositoryToolTab : IMainAreaTab
{
    internal NewRepositoryToolTab(string workspaceId)
    {
        WorkspaceId = workspaceId;
        StartOrder = MainAreaTabOrder.Next();
    }

    /// <inheritdoc />
    public string WorkspaceId { get; }

    /// <summary>
    /// The tab's name.
    /// </summary>
    public string Name => "New Repository Tool";

    /// <inheritdoc />
    public long StartOrder { get; }

    /// <summary>
    /// The tool being written in the form.
    /// </summary>
    public RepositoryToolDraft Draft { get; } = new();
}
