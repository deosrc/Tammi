using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Deosrc.Tammi.Core.Terminals;

/// <summary>
/// The terminals of every workspace. They keep running when a workspace's tab closes, so it can show them again when
/// it reopens, and they all end when this is disposed, as the app closes.
/// </summary>
public sealed class WorkspaceTerminals(TerminalLauncher launcher, ILogger<WorkspaceTerminals>? logger = null)
    : IAsyncDisposable
{
    /// <summary>
    /// The name of a terminal started in the Workspace Folder. One started in a repository is named after its folder.
    /// </summary>
    public const string WorkspaceFolderTerminalName = "Terminal";

    private readonly Lock _lock = new();
    private readonly List<WorkspaceTerminal> _terminals = [];
    private readonly ILogger _logger = logger ?? NullLogger<WorkspaceTerminals>.Instance;
    private bool _disposed;

    /// <summary>
    /// Raised with a workspace's ID when one of its terminals starts, is renamed, exits or is closed. It can be raised
    /// on a background thread.
    /// </summary>
    public event Action<string>? Changed;

    /// <summary>
    /// A workspace's open terminals, in the order they were started.
    /// </summary>
    public IReadOnlyList<WorkspaceTerminal> For(string workspaceId)
    {
        lock (_lock)
        {
            return _terminals.Where(terminal => terminal.WorkspaceId == workspaceId).ToArray();
        }
    }

    /// <summary>
    /// Starts a terminal in a workspace, with the terminal shell from the settings.
    /// </summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="repository">
    /// The repository to start it in, or <c>null</c> to start it in the Workspace Folder.
    /// </param>
    /// <returns>The terminal.</returns>
    /// <exception cref="FileNotFoundException">The shell can't be found.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder to start it in doesn't exist.</exception>
    /// <exception cref="ObjectDisposedException">The app is closing.</exception>
    public WorkspaceTerminal Start(Workspace workspace, WorkspaceRepository? repository = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var folder = repository is null ? workspace.Folder : workspace.GetWorktreePath(repository);
        return Start(workspace, folder, repository?.FolderName ?? WorkspaceFolderTerminalName, null);
    }

    /// <summary>
    /// Starts a terminal in a workspace, with the terminal shell from the settings, and runs a command in it, e.g. for
    /// a repository tool (see <see cref="Tools.RepositoryTool"/>). The command is typed into the shell once it's ready
    /// (see <see cref="CommandDelay"/>), followed by Enter, so the shell stays open when it ends.
    /// </summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="folder">The folder to start it in.</param>
    /// <param name="name">What to name it, e.g. the tool's name. A number is added if another terminal has it.</param>
    /// <param name="command">The command to run.</param>
    /// <returns>The terminal.</returns>
    /// <exception cref="FileNotFoundException">The shell can't be found.</exception>
    /// <exception cref="DirectoryNotFoundException">The folder to start it in doesn't exist.</exception>
    /// <exception cref="ObjectDisposedException">The app is closing.</exception>
    public WorkspaceTerminal StartCommand(Workspace workspace, string folder, string name, string command)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(command);

        return Start(workspace, folder, name, command);
    }

    /// <summary>
    /// How long a command waits, after the shell first writes something (e.g. its prompt), before it's typed: long
    /// enough for the shell to be reading its input, so the command isn't shown twice. If the shell writes nothing
    /// within <see cref="CommandWaitLimit"/>, the command is typed anyway.
    /// </summary>
    public static readonly TimeSpan CommandDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// The longest a command waits for the shell to write something before it's typed.
    /// </summary>
    public static readonly TimeSpan CommandWaitLimit = TimeSpan.FromSeconds(5);

    private WorkspaceTerminal Start(Workspace workspace, string folder, string name, string? command)
    {
        WorkspaceTerminal terminal;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            // The terminal resizes the session to fit as soon as it's shown.
            IPtySession pty;
            try
            {
                pty = launcher.Start(folder, PtySize.Default);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Couldn't start a terminal in {Folder}.", folder);
                throw;
            }

            terminal = new WorkspaceTerminal(
                workspace.Id,
                UniqueName(workspace.Id, name),
                folder,
                pty);
            _terminals.Add(terminal);
        }

        _logger.LogInformation(
            "Started the terminal {Name} (process {ProcessId}) in {Folder}.",
            terminal.Name,
            terminal.Session.Pty.ProcessId,
            folder);
        terminal.Session.TitleChanged += () => Changed?.Invoke(terminal.WorkspaceId);
        terminal.Renamed += () => Changed?.Invoke(terminal.WorkspaceId);
        _ = terminal.Session.Pty.Exited.ContinueWith(
            exited =>
            {
                _logger.LogInformation(
                    "The terminal {Name}'s shell exited with {ExitCode}.",
                    terminal.Name,
                    exited.IsCompletedSuccessfully ? exited.Result : null);
                Changed?.Invoke(terminal.WorkspaceId);
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        Changed?.Invoke(workspace.Id);
        if (command is not null)
        {
            _ = TypeCommandAsync(terminal, command);
        }

        return terminal;
    }

    private async Task TypeCommandAsync(WorkspaceTerminal terminal, string command)
    {
        try
        {
            // Typed before the shell reads its input, the command would be echoed by the terminal and then again by
            // the shell. Its first output (usually the prompt) shows it's starting to read.
            using (var wait = new CancellationTokenSource(CommandWaitLimit))
            {
                try
                {
                    await terminal.Session.OpenReader().ReadAsync(new byte[1], wait.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }

            await Task.Delay(CommandDelay).ConfigureAwait(false);
            if (terminal.HasExited)
            {
                return;
            }

            // Each line is entered as typed: \r is Enter, as a terminal sends it.
            var lines = command.ReplaceLineEndings("\r");
            terminal.Session.Pty.Write(System.Text.Encoding.UTF8.GetBytes(lines + "\r"));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Couldn't run the command in the terminal {Name}.", terminal.Name);
        }
    }

    /// <summary>
    /// Closes a terminal, ending its shell. Closing one that's already closed does nothing.
    /// </summary>
    /// <returns>Completes once the shell has ended, or been given up on.</returns>
    public async Task CloseAsync(WorkspaceTerminal terminal)
    {
        ArgumentNullException.ThrowIfNull(terminal);

        lock (_lock)
        {
            if (!_terminals.Remove(terminal))
            {
                return;
            }
        }

        Changed?.Invoke(terminal.WorkspaceId);
        await terminal.Session.Pty.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Closes all of a workspace's terminals, e.g. before it's deleted.
    /// </summary>
    public Task CloseAllAsync(string workspaceId) =>
        Task.WhenAll(For(workspaceId).Select(CloseAsync));

    /// <summary>
    /// Closes every terminal, and stops new ones from starting.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        WorkspaceTerminal[] terminals;
        lock (_lock)
        {
            _disposed = true;
            terminals = [.. _terminals];
        }

        await Task.WhenAll(terminals.Select(CloseAsync)).ConfigureAwait(false);
    }

    private string UniqueName(string workspaceId, string name)
    {
        var used = _terminals
            .Where(terminal => terminal.WorkspaceId == workspaceId)
            .Select(terminal => terminal.Name)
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
