using System.Collections.Concurrent;
using System.Text;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Deosrc.Tammi.Core.Agents;

/// <summary>
/// The agents of every workspace. A workspace's agents end when its tab closes, and are resumed when it
/// opens again (see <see cref="WorkspaceTabCloser"/>), and they all stop when this is disposed, as the app closes.
/// </summary>
/// <remarks>
/// Each agent's Agent Sessions are recorded in its workspace's <c>.tammi/agent-sessions.json</c> (see
/// <see cref="SessionsOf"/>) as soon as they're known, so they can be resumed after a restart. A repository open in its
/// own tab outside any workspace (see <see cref="StandaloneRepository"/>) has agents too, but it has no <c>.tammi</c>
/// folder, and Tammi never adds files to a repository or its parent folder, so its sessions are recorded in the app's
/// data folder instead and its agents aren't given an initial prompt, which is about a workspace's tasks.
/// </remarks>
public sealed class WorkspaceAgents(
    AgentLauncher launcher,
    ISettingsStore settingsStore,
    TimeProvider timeProvider,
    ILogger<WorkspaceAgents>? logger = null,
    IAppPaths? appPaths = null) : IAsyncDisposable
{
    /// <summary>
    /// The name of an agent whose definition has no name.
    /// </summary>
    public const string DefaultName = "Agent";

    private readonly Lock _lock = new();
    private readonly List<WorkspaceAgent> _agents = [];
    private readonly ILogger _logger = logger ?? NullLogger<WorkspaceAgents>.Instance;
    private readonly ConcurrentDictionary<string, AgentSessionFileStore> _sessionStores =
        new(FileSystemPaths.Comparer);

    private bool _disposed;

    /// <summary>
    /// Raised with a workspace's ID when one of its agents starts, changes state, ends or is closed, or when one of
    /// its Agent Sessions is recorded. It can be raised on a background thread.
    /// </summary>
    public event Action<string>? Changed;

    /// <summary>
    /// Whether the app is closing, and the agents are being closed with it.
    /// </summary>
    public bool IsDisposed
    {
        get
        {
            lock (_lock)
            {
                return _disposed;
            }
        }
    }

    /// <summary>
    /// A workspace's open agents, running or ended, in the order they were started.
    /// </summary>
    public IReadOnlyList<WorkspaceAgent> For(string workspaceId)
    {
        lock (_lock)
        {
            return _agents.Where(agent => agent.WorkspaceId == workspaceId).ToArray();
        }
    }

    /// <summary>
    /// How many agents are running, in every workspace.
    /// </summary>
    public int CountRunning()
    {
        lock (_lock)
        {
            return _agents.Count(agent => !agent.HasExited);
        }
    }

    /// <summary>
    /// The store of a workspace's recorded Agent Sessions, in its <c>.tammi/</c> folder, or for a standalone
    /// repository, in the app's data folder.
    /// </summary>
    public IAgentSessionStore SessionsOf(Workspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var path = StandaloneRepository.IsStandaloneId(workspace.Id)
            ? StandaloneSessionsFile(workspace)
            : Path.Combine(workspace.MetadataFolder, AgentSessionFileStore.DefaultFileName);
        return _sessionStores.GetOrAdd(
            FileSystemPaths.Normalize(path),
            file => new AgentSessionFileStore(file, _logger));
    }

    private string StandaloneSessionsFile(Workspace workspace)
    {
        var directory = (appPaths ?? throw new InvalidOperationException(
            "A repository's agent sessions are kept in the app's data folder, which isn't known.")).DataDirectory;
        var name = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(FileSystemPaths.Normalize(workspace.Id))))[..16];
        return Path.Combine(directory, "repository-agent-sessions", name + ".json");
    }

    /// <summary>
    /// Starts an agent in a workspace, in a new Agent Session, and records the session if it can be resumed.
    /// </summary>
    /// <remarks>
    /// An agent that takes an initial prompt is given the one from the Settings' template, with the path of the
    /// workspace's workspace context file (see <see cref="WorkspaceContextFile"/>). By default it's typed into the
    /// agent's input a moment after it starts, for the user to send (see <see cref="InitialPromptStyle.Prefill"/>);
    /// otherwise it's passed as the definition says, and the agent acts on it at once. The file is written first if it doesn't exist
    /// yet, listing the tasks by their keys until their details are read.
    /// </remarks>
    /// <param name="workspace">The workspace.</param>
    /// <param name="definition">The agent to start.</param>
    /// <param name="repository">
    /// The repository to start it in, or <c>null</c> to start it in the Workspace Folder.
    /// </param>
    /// <returns>
    /// The agent, once it has started and its session has been recorded. If the session couldn't be recorded, the
    /// agent still runs, and says why in <see cref="WorkspaceAgent.SessionProblem"/>.
    /// </returns>
    /// <exception cref="FileNotFoundException">The agent's command can't be found.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder to start it in doesn't exist.</exception>
    /// <exception cref="IOException">The workspace context file couldn't be written.</exception>
    /// <exception cref="ArgumentException">The definition has no command, or its initial prompt can't be passed.</exception>
    /// <exception cref="ObjectDisposedException">The app is closing.</exception>
    public async Task<WorkspaceAgent> StartAsync(
        Workspace workspace,
        AgentDefinition definition,
        WorkspaceRepository? repository = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(definition);

        var folder = repository is null ? workspace.Folder : workspace.GetWorktreePath(repository);
        var initialPrompt = definition.AcceptsInitialPrompt && !StandaloneRepository.IsStandaloneId(workspace.Id)
            ? await CreateInitialPromptAsync(workspace).ConfigureAwait(false)
            : null;

        var prefill = initialPrompt is not null && settingsStore.Current.Agents.InitialPromptStyle == InitialPromptStyle.Prefill;

        // The terminal resizes the session to fit as soon as it's shown.
        var workspaceAgent = await AddAsync(
            workspace,
            definition,
            repository?.FolderName,
            () => launcher.Start(definition, folder, PtySize.Default, prefill ? null : initialPrompt)).ConfigureAwait(false);
        if (prefill)
        {
            _ = PrefillAsync(workspaceAgent.Agent, initialPrompt!);
        }

        return workspaceAgent;
    }

    /// <summary>
    /// How long a change of an agent's title waits before it's recorded with its Agent Session, so an agent that keeps
    /// changing its title (e.g. to animate it while it works) doesn't write the sessions file each time. A title is also
    /// recorded as soon as the agent ends.
    /// </summary>
    public static readonly TimeSpan TitleRecordDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long a prefilled initial prompt waits after the agent starts, so the agent is ready for input.
    /// </summary>
    public static readonly TimeSpan PrefillDelay = TimeSpan.FromSeconds(2);

    private async Task PrefillAsync(Agent agent, string prompt)
    {
        try
        {
            // An agent whose hooks say when it's ready (e.g. after the user answers a trust prompt) is waited for, as
            // typing before then goes to the prompt instead of the input.
            if (agent.Ready is { } ready)
            {
                await Task.WhenAny(ready, agent.Ended).ConfigureAwait(false);
            }

            await Task.Delay(PrefillDelay, timeProvider).ConfigureAwait(false);
            if (agent.Ended.IsCompleted || IsDisposed)
            {
                return;
            }

            // A bracketed paste, so line breaks in the prompt stay in the input instead of sending it.
            agent.Session.Write(Encoding.UTF8.GetBytes($"\u001b[200~{prompt}\u001b[201~"));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Couldn't prefill the initial prompt of {Definition}.", agent.Definition.Name);
        }
    }

    /// <summary>
    /// Resumes one of a workspace's recorded Agent Sessions, with the Agent Definition that has its agent's name now,
    /// in the folder it was started in. The session is recorded again, as started now.
    /// </summary>
    /// <param name="workspace">The workspace the session belongs to.</param>
    /// <param name="session">The session to resume.</param>
    /// <returns>The agent, once it has started and its session has been recorded.</returns>
    /// <exception cref="InvalidOperationException">
    /// No agent has the session's name now, or the session is already running in one of the workspace's agents.
    /// </exception>
    /// <exception cref="FileNotFoundException">The agent's command can't be found.</exception>
    /// <exception cref="DirectoryNotFoundException">The session's folder doesn't exist any more.</exception>
    /// <exception cref="ArgumentException">
    /// The definition has no command or can't resume sessions, or the session's ID isn't one Tammi could have set.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The app is closing.</exception>
    public async Task<WorkspaceAgent> ResumeAsync(Workspace workspace, AgentSession session)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(session);

        var definition = session.FindDefinition(settingsStore.Current.Agents.Definitions)
            ?? throw new InvalidOperationException(
                $"No agent is called \"{session.AgentName}\" now, so the session can't be resumed.");
        if (IsRunning(workspace.Id, session.Id))
        {
            throw new InvalidOperationException("The session is already running.");
        }

        // An agent that ran the session and has just ended may still be recording that, which mustn't replace the
        // resumed session's record.
        await Task.WhenAll(For(workspace.Id)
            .Where(agent => string.Equals(agent.Agent.SessionId, session.Id, StringComparison.OrdinalIgnoreCase))
            .Select(WaitForExitRecordedAsync)).ConfigureAwait(false);

        return await AddAsync(
            workspace,
            definition,
            RepositoryFolderOf(workspace, session.WorkingDirectory),
            () => launcher.Resume(definition, session, PtySize.Default),
            session).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether an Agent Session is running in one of a workspace's agents.
    /// </summary>
    public bool IsRunning(string workspaceId, string sessionId) =>
        For(workspaceId).Any(agent => !agent.HasExited
            && string.Equals(agent.Agent.SessionId, sessionId, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Stops an agent, and keeps it open (as Exited) until it's closed. Stopping one that has ended does nothing.
    /// </summary>
    /// <returns>Completes once the agent has ended and its session been recorded as ended, or been given up on.</returns>
    public async Task StopAsync(WorkspaceAgent agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        await agent.Agent.StopAsync().ConfigureAwait(false);
        await WaitForExitRecordedAsync(agent).ConfigureAwait(false);
    }

    /// <summary>
    /// Closes an agent, stopping it if it's running. Closing one that's already closed does nothing.
    /// </summary>
    /// <returns>Completes once the agent has ended and its session been recorded as ended, or been given up on.</returns>
    public async Task CloseAsync(WorkspaceAgent agent)
    {
        ArgumentNullException.ThrowIfNull(agent);

        lock (_lock)
        {
            if (!_agents.Remove(agent))
            {
                return;
            }
        }

        Changed?.Invoke(agent.WorkspaceId);
        await agent.Agent.StopAsync().ConfigureAwait(false);

        // So its end is recorded before the app closes.
        await WaitForExitRecordedAsync(agent).ConfigureAwait(false);
    }

    /// <summary>
    /// Waits for an agent that has ended to record its session as ended. One whose process hasn't ended (e.g. it
    /// couldn't be stopped) isn't waited for.
    /// </summary>
    private static Task WaitForExitRecordedAsync(WorkspaceAgent agent) =>
        agent.Agent.Ended.IsCompleted ? agent.ExitRecorded : Task.CompletedTask;

    /// <summary>
    /// Dismisses the warning that an agent's session was interrupted (see <see cref="WorkspaceAgent.Interrupted"/>), so
    /// it isn't given again when the session is next resumed. Does nothing if there's no warning.
    /// </summary>
    public async Task DismissInterruptionAsync(Workspace workspace, WorkspaceAgent agent)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(agent);
        if (!agent.DismissInterruption())
        {
            return;
        }

        Changed?.Invoke(agent.WorkspaceId);
        await RecordSessionAsync(agent, SessionsOf(workspace)).ConfigureAwait(false);
    }

    /// <summary>
    /// Closes all of a workspace's agents, e.g. before it's deleted.
    /// </summary>
    public Task CloseAllAsync(string workspaceId) =>
        Task.WhenAll(For(workspaceId).Select(CloseAsync));

    /// <summary>
    /// Closes every agent, and stops new ones from starting.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        WorkspaceAgent[] agents;
        lock (_lock)
        {
            _disposed = true;
            agents = [.. _agents];
        }

        await Task.WhenAll(agents.Select(CloseAsync)).ConfigureAwait(false);
    }

    /// <summary>
    /// The folder name of the repository a folder in a workspace is, e.g. where an Agent Session was started.
    /// </summary>
    /// <returns>
    /// The repository's folder name, or <c>null</c> for the Workspace Folder. A folder that's neither (e.g. a
    /// repository that's no longer in the workspace) is named by its last part.
    /// </returns>
    public static string? RepositoryFolderOf(Workspace workspace, string folder)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        folder = FileSystemPaths.Normalize(folder);
        if (FileSystemPaths.Comparer.Equals(folder, FileSystemPaths.Normalize(workspace.Folder)))
        {
            return null;
        }

        return workspace.Repositories
            .FirstOrDefault(repository => FileSystemPaths.Comparer.Equals(
                folder,
                FileSystemPaths.Normalize(workspace.GetWorktreePath(repository))))
            ?.FolderName ?? Path.GetFileName(folder);
    }

    private async Task<string> CreateInitialPromptAsync(Workspace workspace)
    {
        string contextFile;
        try
        {
            contextFile = await WorkspaceContextFile.CreateIfMissingAsync(workspace).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"The workspace context file for agents couldn't be written. {ex.Message}", ex);
        }

        return InitialPrompt.Expand(settingsStore.Current.Agents.InitialPromptTemplate, contextFile);
    }

    private async Task<WorkspaceAgent> AddAsync(
        Workspace workspace,
        AgentDefinition definition,
        string? repositoryFolder,
        Func<Agent> start,
        AgentSession? resumed = null)
    {
        var agentName = string.IsNullOrWhiteSpace(definition.Name) ? DefaultName : definition.Name.Trim();
        var baseName = repositoryFolder is null ? agentName : $"{agentName} ({repositoryFolder})";
        WorkspaceAgent agent;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            Agent started;
            try
            {
                started = start();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Couldn't start the agent {Definition}.", agentName);
                throw;
            }

            agent = new WorkspaceAgent(
                workspace.Id,
                UniqueName(workspace.Id, baseName),
                started,
                timeProvider.GetUtcNow(),
                resumed);
            _agents.Add(agent);
        }

        _logger.LogInformation(
            "Started the agent {Name} (process {ProcessId}) in {Folder}, session {SessionId}.",
            agent.Name,
            agent.Agent.Session.ProcessId,
            agent.Agent.WorkingDirectory,
            agent.Agent.SessionId);
        _ = agent.Agent.Session.Exited.ContinueWith(
            exited => _logger.LogInformation(
                "The agent {Name} exited with {ExitCode}.",
                agent.Name,
                exited.IsCompletedSuccessfully ? exited.Result : null),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        var store = SessionsOf(workspace);
        agent.Agent.StateChanged += changed =>
        {
            // Recorded as it changes, so it's known even if Tammi doesn't get to close the agent.
            var record = agent.NoteState();
            Changed?.Invoke(agent.WorkspaceId);
            if (record)
            {
                _ = RecordSessionAsync(agent, store);
            }
        };
        agent.Session.TitleChanged += () =>
        {
            Changed?.Invoke(agent.WorkspaceId);
            _ = RecordTitleLaterAsync(agent, store);
        };

        agent.Renamed += () =>
        {
            Changed?.Invoke(agent.WorkspaceId);
            _ = RecordRenameAsync(agent, store);
        };

        // Raised when the agent's hooks report its session, or that it has moved to another one.
        agent.Agent.SessionIdChanged += changed =>
        {
            var ended = agent.NoteNewSession(timeProvider.GetUtcNow());
            _ = RecordNewSessionAsync(agent, store, ended);
        };
        // In case its hooks reported a state before it was followed.
        agent.NoteState();
        Changed?.Invoke(workspace.Id);

        await RecordSessionAsync(agent, store).ConfigureAwait(false);
        agent.ExitRecorded = RecordExitAsync(agent, store);
        return agent;
    }

    private async Task RecordNewSessionAsync(WorkspaceAgent agent, IAgentSessionStore store, AgentSession? ended)
    {
        if (ended is not null)
        {
            await RecordAsync(agent, store, ended).ConfigureAwait(false);
        }

        await RecordSessionAsync(agent, store).ConfigureAwait(false);
    }

    /// <summary>
    /// Records the agent's session with its last title, a moment after the title changes (see
    /// <see cref="TitleRecordDelay"/>). Changes made while it waits are recorded together.
    /// </summary>
    private async Task RecordTitleLaterAsync(WorkspaceAgent agent, IAgentSessionStore store)
    {
        if (!agent.ScheduleTitleRecord())
        {
            return;
        }

        try
        {
            await Task.Delay(TitleRecordDelay, timeProvider).ConfigureAwait(false);
        }
        finally
        {
            agent.EndTitleRecord();
        }

        if (agent.TitleNeedsRecording)
        {
            await RecordSessionAsync(agent, store).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Records the agent's session with the name the user has just given it. An agent that has ended only updates its
    /// own record: not one that has been forgotten, or resumed since.
    /// </summary>
    private async Task RecordRenameAsync(WorkspaceAgent agent, IAgentSessionStore store)
    {
        if (agent.HasExited)
        {
            var sessions = await store.ListAsync().ConfigureAwait(false);
            if (!sessions.Any(session => session.Id == agent.Agent.SessionId
                    && session.LastStartedAt == agent.SessionStartedAt))
            {
                return;
            }
        }

        await RecordSessionAsync(agent, store).ConfigureAwait(false);
    }

    /// <summary>
    /// Records the agent's session as ended, with its last title, once its process ends.
    /// </summary>
    private async Task RecordExitAsync(WorkspaceAgent agent, IAgentSessionStore store)
    {
        await agent.Agent.Ended.ConfigureAwait(false);
        agent.NoteEnded(timeProvider.GetUtcNow());
        await RecordSessionAsync(agent, store).ConfigureAwait(false);
    }

    private async Task RecordSessionAsync(WorkspaceAgent agent, IAgentSessionStore store)
    {
        if (agent.SessionToRecord() is { } session)
        {
            await RecordAsync(agent, store, session).ConfigureAwait(false);
        }
    }

    private async Task RecordAsync(WorkspaceAgent agent, IAgentSessionStore store, AgentSession session)
    {
        try
        {
            await store.RecordAsync(session).ConfigureAwait(false);
            agent.SessionProblem = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Couldn't record the session of the agent {Name}.", agent.Name);
            agent.SessionProblem =
                $"The agent's session couldn't be recorded, so it can't be resumed after a restart. {ex.Message}";
        }

        Changed?.Invoke(agent.WorkspaceId);
    }

    private string UniqueName(string workspaceId, string name)
    {
        var used = _agents
            .Where(agent => agent.WorkspaceId == workspaceId)
            .Select(agent => agent.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(name))
        {
            return name;
        }

        var number = 2;
        while (used.Contains($"{name} {number}"))
        {
            number++;
        }

        return $"{name} {number}";
    }
}
