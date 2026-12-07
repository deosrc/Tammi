using Deosrc.Tammi.Core.Agents;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// Closes a workspace's tab, and ends the workspace's agents with it, so none is left running with no tab to show it.
/// </summary>
/// <remarks>
/// The agents that were open stay in the workspace's saved tabs, so opening its tab again resumes their Agent Sessions
/// (see <see cref="WorkspaceTabRestorer"/>), as after a restart. Each session stays recorded when its agent closes (see
/// <see cref="WorkspaceAgents.CloseAsync"/>).
/// </remarks>
public sealed class WorkspaceTabCloser(WorkspaceTabs tabs, WorkspaceAgents agents, WorkspaceTabRestorer restorer)
{
    /// <summary>
    /// How many of a workspace's agents are running, which closing its tab would stop.
    /// </summary>
    public int CountRunningAgents(string workspaceId) =>
        agents.For(workspaceId).Count(agent => !agent.HasExited);

    /// <summary>
    /// Closes a workspace's tab and all of its agents.
    /// </summary>
    /// <returns>
    /// The tab to show instead if the closed tab was being shown (see <see cref="WorkspaceTabs.Close"/>).
    /// </returns>
    public async Task<WorkspaceTab?> CloseAsync(string workspaceId)
    {
        // What's saved is brought up to date, then left alone as the agents close, so they're resumed with the tab.
        await restorer.WhenSavedAsync().ConfigureAwait(false);
        restorer.Forget(workspaceId);

        // The tab closes before the agents stop, so it doesn't wait for them.
        var next = tabs.Close(workspaceId);
        await agents.CloseAllAsync(workspaceId).ConfigureAwait(false);
        return next;
    }
}
