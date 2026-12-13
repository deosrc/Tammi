using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.UI.Workspaces;

/// <summary>
/// The clone outside the workspace of a Remote-only Repository chosen in <see cref="RepositoryPicker"/>, made with
/// <see cref="RepositoryCloneForm"/>. Once it's cloned, it's a Local Repository, and it takes the Remote-only
/// Repository's place in the draft (see <see cref="WorkspaceDraft.ReplaceWithClone"/>).
/// </summary>
/// <remarks>
/// It's kept per draft (see <see cref="RepositoryPickerClones"/>), outside the picker, so a clone carries on while the
/// user is elsewhere in the app, and still updates the draft when it's done.
/// </remarks>
public sealed class RepositoryPickerClone(
    WorkspaceDraft draft,
    IRepositoryCatalogue catalogue,
    RepositoryCloner cloner,
    ISettingsStore settings,
    IGitWorktreeService worktrees)
{
    /// <summary>
    /// The clone's choices and state while its form is shown, or <see langword="null"/>.
    /// </summary>
    public RepositoryCloneSession? Session { get; private set; }

    /// <summary>
    /// The chosen Remote-only Repository being cloned, while <see cref="Session"/> is set.
    /// </summary>
    public WorkspaceDraftRepository? Repository { get; private set; }

    /// <summary>
    /// Raised when the clone starts, finishes or is closed, and when the Local Repository it made has loaded. It can be
    /// raised on any thread.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Shows the clone form for a chosen Remote-only Repository, unless another clone is running.
    /// </summary>
    public void Start(WorkspaceDraftRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (repository.RemoteOnlyRepository is not { } remoteOnly || Session?.IsCloning == true)
        {
            return;
        }

        Close();
        Repository = repository;
        Session = new RepositoryCloneSession(remoteOnly, settings.Current.Git, cloner)
        {
            Protocol = repository.Protocol,
        };
        Session.Changed += OnSessionChanged;
        Changed?.Invoke();
    }

    /// <summary>
    /// Closes the clone form, unless the clone is running.
    /// </summary>
    public void Close()
    {
        if (Session is not { } session || session.IsCloning)
        {
            return;
        }

        session.Changed -= OnSessionChanged;
        Session = null;
        Repository = null;
        Changed?.Invoke();
    }

    private void OnSessionChanged()
    {
        // The session reports git's progress on git's thread, but it's done on the thread that started it.
        if (Session is { IsCloning: false, Cloned: { } path } session && Repository is { } repository)
        {
            session.Changed -= OnSessionChanged;
            Session = null;
            Repository = null;
            _ = UseCloneAsync(repository, path, session.Url);
        }
    }

    /// <summary>
    /// Puts the clone, now a Local Repository, in the Remote-only Repository's place, and finds its merge target.
    /// </summary>
    private async Task UseCloneAsync(WorkspaceDraftRepository repository, string path, string? url)
    {
        // The cloner scans the catalogue again before it's done, so the clone is in it, unless something else went
        // wrong. Then it's used as the clone it is.
        var clone = catalogue.Current.Repositories.FirstOrDefault(local =>
                FileSystemPaths.Comparer.Equals(FileSystemPaths.Normalize(local.Path), FileSystemPaths.Normalize(path)))
            ?? new CatalogueRepository
            {
                Path = path,
                Remotes = url is null ? [] : [new GitRemote(GitWorktreeService.DefaultRemote, url)],
            };
        var chosen = draft.ReplaceWithClone(repository, clone);
        Changed?.Invoke();
        if (chosen is { IsLoaded: false, IsLoading: false })
        {
            await chosen.LoadAsync(worktrees);
            Changed?.Invoke();
        }
    }
}
