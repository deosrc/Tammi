using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Settings;

namespace Deosrc.Tammi.UI.Workspaces;

/// <summary>
/// The clone of a Remote-only Repository: the choices made in <see cref="RepositoryCloneForm"/> (parent folder, folder
/// name and URL), and the clone once it's started. It's kept outside the form, so a clone carries on while the user is
/// elsewhere in the app, and is still shown when they come back.
/// </summary>
public sealed class RepositoryCloneSession
{
    private readonly RepositoryCloner _cloner;
    private readonly List<string> _parentFolders;
    private CancellationTokenSource? _clone;

    /// <param name="repository">The repository to clone.</param>
    /// <param name="settings">The Repositories settings, whose Monitored Folders are offered as parent folders.</param>
    /// <param name="cloner">Clones the repository.</param>
    public RepositoryCloneSession(RemoteOnlyRepository repository, GitSettings settings, RepositoryCloner cloner)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(settings);
        Repository = repository;
        Settings = settings;
        _cloner = cloner;
        _parentFolders = [.. settings.MonitoredFolders];
        ParentFolder = _parentFolders.FirstOrDefault();
        FolderName = repository.Name;

        // SSH is the default, unless the integrations give only an HTTPS URL.
        Protocol = SshUrl is null && HttpsUrl is not null ? CloneProtocol.Https : CloneProtocol.Ssh;
    }

    /// <summary>
    /// The repository being cloned.
    /// </summary>
    public RemoteOnlyRepository Repository { get; }

    /// <summary>
    /// The Repositories settings as they were when the session started.
    /// </summary>
    public GitSettings Settings { get; }

    /// <summary>
    /// The parent folders to choose from: the Monitored Folders, then any folder the user browsed to.
    /// </summary>
    public IReadOnlyList<string> ParentFolders => _parentFolders;

    /// <summary>
    /// The folder the clone goes in: the first Monitored Folder until the user chooses another, or
    /// <see langword="null"/> when there are none.
    /// </summary>
    public string? ParentFolder { get; set; }

    /// <summary>
    /// The clone's folder name: the repository's name until the user changes it.
    /// </summary>
    public string FolderName { get; set; }

    /// <summary>
    /// Whether the clone uses the SSH URL (the default) or the HTTPS one.
    /// </summary>
    public CloneProtocol Protocol { get; set; }

    /// <summary>
    /// The repository's SSH clone URL, or <see langword="null"/> if its integrations give none.
    /// </summary>
    public string? SshUrl => RepositoryCloner.CloneUrlOf(Repository, CloneProtocol.Ssh);

    /// <summary>
    /// The repository's HTTPS clone URL, or <see langword="null"/> if its integrations give none.
    /// </summary>
    public string? HttpsUrl => RepositoryCloner.CloneUrlOf(Repository, CloneProtocol.Https);

    /// <summary>
    /// The URL the clone uses, as <see cref="Protocol"/> says.
    /// </summary>
    public string? Url => Protocol == CloneProtocol.Https ? HttpsUrl : SshUrl;

    /// <summary>
    /// Why the parent folder can't be used, or <see langword="null"/>.
    /// </summary>
    public string? ParentFolderProblem => RepositoryCloner.CheckParentFolder(ParentFolder);

    /// <summary>
    /// Why the folder name can't be used, or <see langword="null"/>.
    /// </summary>
    public string? FolderNameProblem => RepositoryCloner.CheckFolderName(FolderName);

    /// <summary>
    /// The clone's full path, or <see langword="null"/> while the parent folder or folder name can't be used.
    /// </summary>
    public string? Path => Request?.Path;

    /// <summary>
    /// Why the repository can't be cloned as chosen (e.g. the folder already exists), or <see langword="null"/> if it
    /// can. While the parent folder or folder name can't be used, see their own problems.
    /// </summary>
    public string? Problem => Url is null
        ? $"The integration gives no {(Protocol == CloneProtocol.Https ? "HTTPS" : "SSH")} URL for this repository."
        : Request is { } request ? RepositoryCloner.Check(request) : null;

    /// <summary>
    /// The Monitored Folder the clone would be in, so the catalogue's scan finds it, or <see langword="null"/> if it
    /// would be in none, so it's added to the manually added local repositories.
    /// </summary>
    public string? MonitoredFolder => Path is { } path ? RepositoryCloner.MonitoredFolderOf(path, Settings) : null;

    /// <summary>
    /// Whether the repository can be cloned as chosen, and isn't being cloned.
    /// </summary>
    public bool CanClone => !IsCloning && Cloned is null && Request is not null && Problem is null;

    /// <summary>
    /// Whether the clone is running.
    /// </summary>
    public bool IsCloning { get; private set; }

    /// <summary>
    /// Whether the user has cancelled the clone and it's stopping.
    /// </summary>
    public bool IsCancelling { get; private set; }

    /// <summary>
    /// Git's latest progress line, e.g. <c>Receiving objects:  40% (4/10)</c>, while the clone runs.
    /// </summary>
    public string? Progress { get; private set; }

    /// <summary>
    /// Why the last clone failed, or <see langword="null"/>.
    /// </summary>
    public RepositoryCloneException? Failure { get; private set; }

    /// <summary>
    /// The clone's full path once it's made, or <see langword="null"/>.
    /// </summary>
    public string? Cloned { get; private set; }

    /// <summary>
    /// Raised when the session changes, e.g. git reports progress. It can be raised on any thread.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Chooses <paramref name="folder"/> as the parent folder, adding it to <see cref="ParentFolders"/> if it isn't
    /// there.
    /// </summary>
    public void ChooseParentFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        folder = FileSystemPaths.Normalize(folder);
        if (!_parentFolders.Contains(folder, FileSystemPaths.Comparer))
        {
            _parentFolders.Add(folder);
        }

        ParentFolder = _parentFolders.First(existing => FileSystemPaths.Comparer.Equals(existing, folder));
    }

    /// <summary>
    /// Clones the repository as chosen. A failure is kept in <see cref="Failure"/>, and a cancelled clone leaves the
    /// choices as they were.
    /// </summary>
    /// <returns>Whether the repository was cloned.</returns>
    public async Task<bool> CloneAsync()
    {
        if (!CanClone || Request is not { } request)
        {
            return false;
        }

        IsCloning = true;
        IsCancelling = false;
        Failure = null;
        Progress = null;
        using var clone = _clone = new CancellationTokenSource();
        Changed?.Invoke();
        try
        {
            Cloned = await _cloner.CloneAsync(request, new Reporter(this), clone.Token);
            return true;
        }
        catch (RepositoryCloneException ex)
        {
            Failure = ex;
            return false;
        }
        catch (OperationCanceledException)
        {
            // Cancelled by the user. Nothing is left on disk.
            return false;
        }
        finally
        {
            _clone = null;
            IsCloning = false;
            IsCancelling = false;
            Progress = null;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Stops the clone, which removes what it created.
    /// </summary>
    public void Cancel()
    {
        if (_clone is not { } clone)
        {
            return;
        }

        IsCancelling = true;
        Changed?.Invoke();
        try
        {
            clone.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The clone has just finished.
        }
    }

    private RepositoryCloneRequest? Request =>
        Url is { } url && ParentFolderProblem is null && FolderNameProblem is null
            ? new RepositoryCloneRequest(url, ParentFolder!, FolderName)
            : null;

    // Reports on git's thread, so the form shows each line straight away.
    private sealed class Reporter(RepositoryCloneSession session) : IProgress<string>
    {
        public void Report(string value)
        {
            if (value.Length == 0)
            {
                return;
            }

            session.Progress = value;
            session.Changed?.Invoke();
        }
    }
}
