using System.Text.Json.Serialization;

namespace Deosrc.Tammi.Core.Agents;

/// <summary>
/// A recorded Agent Session: one conversation with an agent, which can be resumed after Tammi restarts with the
/// agent's own resume command (see <see cref="AgentLauncher.Resume"/>).
/// </summary>
/// <param name="Id">The session's ID, as the agent knows it.</param>
/// <param name="AgentName">The name of the Agent Definition the session was started with.</param>
/// <param name="WorkingDirectory">
/// The folder the agent was started in. Agents keep their sessions per folder, so it's resumed there too.
/// </param>
/// <param name="LastStartedAt">When the session was started, or last resumed.</param>
/// <param name="CreatedAt">
/// When the session was first started, or <c>null</c> if it isn't known, e.g. for a session recorded before Tammi kept
/// it.
/// </param>
/// <param name="LastEndedAt">
/// When the session last ended: when its agent's process ended, or the agent moved to another session. It's
/// <c>null</c> while it's running, or if its end wasn't seen.
/// </param>
/// <param name="LastTitle">
/// The last title the agent set for its terminal in the session (see <see cref="Terminals.TerminalSession.Title"/>),
/// which helps tell sessions apart, or <c>null</c> if it hasn't set one.
/// </param>
/// <param name="Unfinished">
/// Whether the agent was part way through its work when last seen: <see cref="AgentState.Working"/> or
/// <see cref="AgentState.NeedsInput"/>. It stays set if the agent ends then, e.g. as Tammi closes, so resuming the
/// session warns that it was interrupted (see <see cref="WorkspaceAgent.Interrupted"/>). Agents without hooks don't
/// report their work, so it's never set for them.
/// </param>
/// <param name="UserName">
/// The name the user gave the agent's tab, which the agent has again when the session is resumed, or <c>null</c> if they
/// haven't.
/// </param>
public sealed record AgentSession(
    string Id,
    string AgentName,
    string WorkingDirectory,
    DateTimeOffset LastStartedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CreatedAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? LastEndedAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LastTitle = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Unfinished = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? UserName = null)
{
    /// <summary>
    /// Records the session an agent is running.
    /// </summary>
    /// <param name="agent">The agent, just started or resumed.</param>
    /// <param name="startedAt">When it was started or resumed.</param>
    /// <param name="lastTitle">The last title the agent set for its terminal in the session, if any.</param>
    /// <returns>The session, or <c>null</c> if the agent's session can't be resumed.</returns>
    public static AgentSession? Of(Agent agent, DateTimeOffset startedAt, string? lastTitle = null)
    {
        ArgumentNullException.ThrowIfNull(agent);
        return agent.SessionId is { } id
            ? new AgentSession(id, agent.Definition.Name, agent.WorkingDirectory, startedAt, LastTitle: lastTitle)
            : null;
    }

    /// <summary>
    /// Whether <paramref name="id"/> is an ID Tammi could have given a session: a UUID. Other IDs aren't resumed, so a
    /// changed file can't pass the agent other arguments in place of the ID.
    /// </summary>
    public static bool IsValidId(string? id) => Guid.TryParseExact(id, "D", out _);

    /// <summary>
    /// Finds the session's Agent Definition among <paramref name="definitions"/>, by name.
    /// </summary>
    /// <returns>The definition, or <c>null</c> if no agent has the session's name now.</returns>
    public AgentDefinition? FindDefinition(IEnumerable<AgentDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        return definitions.FirstOrDefault(definition =>
            string.Equals(definition.Name?.Trim(), AgentName.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
