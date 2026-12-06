using Deosrc.Tammi.Core.Agents;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// Closes a workspace's tab, and the workspace's agents with it, so none is left running with no tab to show it.
/// </summary>
/// <remarks>
/// Each agent's Agent Session stays recorded, so it can be resumed later (see <see cref="WorkspaceAgents.CloseAsync"/>).
/// </remarks>
public sealed class WorkspaceTabCloser(WorkspaceTabs tabs, WorkspaceAgents agents)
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
        // The tab closes first, so it doesn't wait for the agents to stop.
        var next = tabs.Close(workspaceId);
        await agents.CloseAllAsync(workspaceId).ConfigureAwait(false);
        return next;
    }
}
