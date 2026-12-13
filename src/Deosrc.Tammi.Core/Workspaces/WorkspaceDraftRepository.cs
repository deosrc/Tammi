using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// A repository chosen in the Create Workspace flow, with its worktree's folder name and merge target.
/// </summary>
/// <remarks>
/// <para>
/// The folder name follows the suggestion (see <see cref="WorktreeFolderNames.Suggest"/>) until the user edits it, like
/// the workspace's name. The branch is the workspace's, until the user enters another for this repository. The merge
/// target is the remote's default branch, found by <see cref="LoadAsync"/>, until the user chooses another.
/// </para>
/// <para>
/// A Remote-only Repository (see <see cref="RemoteOnlyRepository"/>) has no clone yet. The user either clones it outside
/// the workspace, which makes it a Local Repository (see <see cref="WorkspaceDraft.ReplaceWithClone"/>), or chooses to
/// clone it into the workspace (see <see cref="ClonesIntoWorkspace"/>). Until then it can't be created.
/// </para>
/// </remarks>
public sealed class WorkspaceDraftRepository
{
    private readonly WorkspaceDraft _draft;
    private readonly GitRemote? _remote;
    private string _folderName = string.Empty;
    private string _mergeTarget = string.Empty;
    private readonly HashSet<TaskReference> _chosenForTasks = [];

    internal WorkspaceDraftRepository(WorkspaceDraft draft, CatalogueRepository repository)
    {
        _draft = draft;
        BranchName = draft.BranchName;
        Repository = repository;
        _remote = ChooseRemote(repository);
        Owner = GitRemoteUrls.GetOwner(_remote?.Url)
            ?? Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(repository.Path)));
    }

    internal WorkspaceDraftRepository(WorkspaceDraft draft, RemoteOnlyRepository repository)
    {
        _draft = draft;
        BranchName = draft.BranchName;
        RemoteOnlyRepository = repository;
        Owner = repository.IntegrationRepositories[0].Owner;

        // SSH is the default, unless the integrations give only an HTTPS URL, as when cloning it outside the workspace.
        Protocol = RepositoryCloner.CloneUrlOf(repository, CloneProtocol.Ssh) is null
            && RepositoryCloner.CloneUrlOf(repository, CloneProtocol.Https) is not null
                ? CloneProtocol.Https
                : CloneProtocol.Ssh;
    }

    /// <summary>
    /// The Local Repository, or <see langword="null"/> for a <see cref="RemoteOnlyRepository"/>.
    /// </summary>
    public CatalogueRepository? Repository { get; }

    /// <summary>
    /// The Remote-only Repository, which has no clone yet, or <see langword="null"/> for a Local Repository.
    /// </summary>
    public RemoteOnlyRepository? RemoteOnlyRepository { get; }

    /// <summary>
    /// Whether it's a Remote-only Repository, with no clone yet.
    /// </summary>
    public bool IsRemoteOnly => RemoteOnlyRepository is not null;

    /// <summary>
    /// The repository's name, e.g. <c>api</c>.
    /// </summary>
    public string Name => Repository?.Name ?? RemoteOnlyRepository!.Name;

    /// <summary>
    /// Identifies the repository among those chosen: the Local Repository's path, or the Remote-only Repository's key.
    /// </summary>
    public string Key => Repository?.Path ?? $"remote:{RemoteOnlyRepository!.Key}";

    /// <summary>
    /// Whether a Remote-only Repository is to be cloned into the Workspace Folder, for a one-off change: it isn't added
    /// to the Repository Catalogue, and it's deleted with the workspace. Call <see cref="LoadAsync"/> after setting it,
    /// to find its merge target. Always <see langword="false"/> for a Local Repository.
    /// </summary>
    public bool ClonesIntoWorkspace
    {
        get;
        set => field = value && IsRemoteOnly;
    }

    /// <summary>
    /// Whether a clone into the workspace uses the SSH URL (the default) or the HTTPS one.
    /// </summary>
    public CloneProtocol Protocol { get; set; }

    /// <summary>
    /// The URL a Remote-only Repository is cloned from, as <see cref="Protocol"/> says, or <see langword="null"/> for a
    /// Local Repository, or if the integrations give no such URL.
    /// </summary>
    public string? CloneUrl => RemoteOnlyRepository is { } repository
        ? RepositoryCloner.CloneUrlOf(repository, Protocol)
        : null;

    /// <summary>
    /// Why a Remote-only Repository can't be added as it is, e.g. the user hasn't chosen where to clone it, or
    /// <see langword="null"/> if it can (and always for a Local Repository).
    /// </summary>
    public string? CloneProblem => !IsRemoteOnly
        ? null
        : !ClonesIntoWorkspace
            ? "Clone it outside the workspace, or into it."
            : CloneUrl is null
                ? $"The integration gives no {(Protocol == CloneProtocol.Https ? "HTTPS" : "SSH")} URL for this repository."
                : null;

    /// <summary>
    /// The remote that's fetched, and whose default branch is the base: <c>origin</c>, or the first remote if there's
    /// no <c>origin</c>. <see langword="null"/> if the repository has no remotes. For a Remote-only Repository, it's the
    /// <c>origin</c> its clone will have, or <see langword="null"/> while there's no <see cref="CloneUrl"/>.
    /// </summary>
    public GitRemote? Remote => IsRemoteOnly
        ? CloneUrl is { } url ? new GitRemote(GitWorktreeService.DefaultRemote, url) : null
        : _remote;

    /// <summary>
    /// The tasks this repository was chosen for automatically, because they belong to it. Empty if the user chose it.
    /// </summary>
    public IReadOnlyCollection<TaskReference> ChosenForTasks => _chosenForTasks;

    /// <summary>
    /// The owner put in front of the folder name when it clashes: from <see cref="Remote"/>'s URL, or the name of the
    /// folder the Local Repository is in.
    /// </summary>
    public string? Owner { get; }

    /// <summary>
    /// The worktree's folder name, as entered or suggested. Setting it to anything but blank stops it following the
    /// suggestion, and clearing it makes it follow again the next time the repositories change.
    /// </summary>
    public string FolderName
    {
        get => _folderName;
        set
        {
            _folderName = value ?? string.Empty;
            IsFolderNameEdited = !string.IsNullOrWhiteSpace(_folderName);
            _draft.FollowFolderNameSuggestions(except: this);
        }
    }

    /// <summary>
    /// Whether the user entered the <see cref="FolderName"/>.
    /// </summary>
    public bool IsFolderNameEdited { get; private set; }

    /// <summary>
    /// Why the <see cref="FolderName"/> can't be used, or <see langword="null"/> if it can.
    /// </summary>
    public string? FolderNameProblem => WorktreeFolderNames.Validate(
        _folderName,
        _draft.Repositories.Where(other => other != this).Select(other => other.FolderName)
            .Concat(_draft.ExistingRepositories.Select(existing => existing.FolderName)));

    /// <summary>
    /// The branch the worktree is on. It starts as, and follows, the workspace's <see cref="WorkspaceDraft.BranchName"/>
    /// while they match. If the branch already exists in the repository it's reused, and otherwise it's created.
    /// </summary>
    public string BranchName { get; set; } = string.Empty;

    /// <summary>
    /// Why the <see cref="BranchName"/> can't be used, or <see langword="null"/> if it might. Git has the final say
    /// (see <see cref="WorkspaceCreator.CheckAsync"/>).
    /// </summary>
    public string? BranchNameProblem => string.IsNullOrWhiteSpace(BranchName) ? "Enter a branch name." : null;

    /// <summary>
    /// Whether the <see cref="BranchName"/> is an existing branch, so it's reused. Only known once the branches are
    /// loaded (see <see cref="IsLoaded"/>).
    /// </summary>
    public bool BranchExists => ExistingBranches.Contains(BranchName.Trim(), StringComparer.Ordinal);

    /// <summary>
    /// The existing branches to choose from, without the remote's name, once they're loaded.
    /// </summary>
    public IReadOnlyList<string> ExistingBranches
    {
        get
        {
            string prefix = Remote is { } remote ? remote.Name + "/" : string.Empty;
            return
            [
                .. Branches
                    .Select(branch => prefix.Length > 0 && branch.StartsWith(prefix, StringComparison.Ordinal)
                        ? branch[prefix.Length..]
                        : branch)
                    .Distinct(StringComparer.Ordinal),
            ];
        }
    }

    /// <summary>
    /// What the workspace's branch starts from, e.g. <c>origin/main</c>. Empty until <see cref="LoadAsync"/> finds the
    /// remote's default branch, or if it can't.
    /// </summary>
    public string MergeTarget
    {
        get => _mergeTarget;
        set
        {
            _mergeTarget = value ?? string.Empty;
            IsMergeTargetEdited = true;
        }
    }

    /// <summary>
    /// Whether the user chose the <see cref="MergeTarget"/>.
    /// </summary>
    public bool IsMergeTargetEdited { get; private set; }

    /// <summary>
    /// The remote's default branch, e.g. <c>origin/main</c>, once it's found.
    /// </summary>
    public string? DefaultBranch { get; private set; }

    /// <summary>
    /// The branches the base can be chosen from, once they're loaded.
    /// </summary>
    public IReadOnlyList<string> Branches { get; private set; } = [];

    /// <summary>
    /// Whether <see cref="LoadAsync"/> is running.
    /// </summary>
    public bool IsLoading { get; private set; }

    /// <summary>
    /// Whether <see cref="LoadAsync"/> has finished, whether or not it found the default branch.
    /// </summary>
    public bool IsLoaded { get; private set; }

    /// <summary>
    /// Why the remote couldn't be fetched, or <see langword="null"/>. The branches fetched before are still offered.
    /// </summary>
    public string? FetchProblem { get; private set; }

    /// <summary>
    /// Why the remote's default branch couldn't be found, or <see langword="null"/>.
    /// </summary>
    public string? DefaultBranchProblem { get; private set; }

    /// <summary>
    /// Fetches <see cref="Remote"/>, then finds its default branch, which becomes the <see cref="MergeTarget"/> unless
    /// the user has chosen one, and the branches to choose from. For a Remote-only Repository to clone into the
    /// workspace, it asks the remote for them instead, and for one not yet to be cloned into it, it does nothing.
    /// </summary>
    public async Task LoadAsync(IGitWorktreeService worktrees, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(worktrees);
        if (IsRemoteOnly)
        {
            if (ClonesIntoWorkspace)
            {
                await LoadRemoteAsync(worktrees, cancellationToken).ConfigureAwait(true);
            }

            return;
        }

        // The continuations stay on the caller's context (the UI's), which reads this state as it renders.
        IsLoading = true;
        try
        {
            if (Remote is { } remote)
            {
                try
                {
                    await worktrees.FetchAsync(Repository!.Path, remote.Name, cancellationToken).ConfigureAwait(true);
                    FetchProblem = null;
                }
                catch (GitException ex)
                {
                    FetchProblem = $"Couldn't fetch '{remote.Name}'. {ex.Message}";
                }

                try
                {
                    DefaultBranch = await worktrees.GetDefaultBranchAsync(Repository!.Path, remote.Name, cancellationToken)
                        .ConfigureAwait(true);
                    DefaultBranchProblem = null;
                }
                catch (GitException ex)
                {
                    DefaultBranchProblem = ex.Message;
                }
            }
            else
            {
                DefaultBranchProblem = "The repository has no remotes, so choose the branch to start from.";
            }

            try
            {
                Branches = await worktrees.ListBranchesAsync(Repository!.Path, cancellationToken).ConfigureAwait(true);
            }
            catch (GitException)
            {
                // Only offered as suggestions, so the user can still enter a branch.
                Branches = [];
            }

            if (!IsMergeTargetEdited && DefaultBranch is not null)
            {
                _mergeTarget = DefaultBranch;
            }

            IsLoaded = true;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Asks the remote of a Remote-only Repository for its branches and default branch, as they'll be in its clone,
    /// e.g. <c>origin/main</c>.
    /// </summary>
    private async Task LoadRemoteAsync(IGitWorktreeService worktrees, CancellationToken cancellationToken)
    {
        IsLoading = true;
        try
        {
            string prefix = GitWorktreeService.DefaultRemote + "/";
            if (CloneUrl is not { } url)
            {
                FetchProblem = null;
                DefaultBranch = null;
                DefaultBranchProblem = CloneProblem;
                Branches = [];
            }
            else
            {
                try
                {
                    var remote = await worktrees.ListRemoteBranchesAsync(url, cancellationToken).ConfigureAwait(true);
                    FetchProblem = null;
                    Branches = [.. remote.Branches.Select(branch => prefix + branch)];
                    DefaultBranch = remote.DefaultBranch is { } branch ? prefix + branch : null;
                    DefaultBranchProblem = DefaultBranch is null
                        ? "The remote has no default branch, so choose the branch to start from."
                        : null;
                }
                catch (GitException ex)
                {
                    FetchProblem = $"Couldn't read the branches of '{url}'. {ex.Message}";
                    DefaultBranch = null;
                    DefaultBranchProblem = FetchProblem;
                    Branches = [];
                }
            }

            if (!IsMergeTargetEdited && DefaultBranch is not null)
            {
                _mergeTarget = DefaultBranch;
            }

            IsLoaded = true;
        }
        finally
        {
            IsLoading = false;
        }
    }

    internal void AddChosenForTask(TaskReference task) => _chosenForTasks.Add(task);

    /// <summary>
    /// Takes on the choices made for a Remote-only Repository that's been cloned outside the workspace and is now this
    /// Local Repository: the tasks it was chosen for, and the folder name, branch and merge target the user entered.
    /// </summary>
    internal void TakeChoicesFrom(WorkspaceDraftRepository other)
    {
        foreach (var task in other._chosenForTasks)
        {
            _chosenForTasks.Add(task);
        }

        if (other.IsFolderNameEdited)
        {
            _folderName = other._folderName;
            IsFolderNameEdited = true;
        }

        BranchName = other.BranchName;
        if (other.IsMergeTargetEdited)
        {
            MergeTarget = other.MergeTarget;
        }
    }

    /// <summary>
    /// The remote a repository is fetched from: <c>origin</c>, or its first remote if there's no <c>origin</c>.
    /// </summary>
    internal static GitRemote? ChooseRemote(CatalogueRepository repository) =>
        repository.Remotes.FirstOrDefault(remote => remote.Name == GitWorktreeService.DefaultRemote)
            ?? repository.Remotes.FirstOrDefault();

    /// <summary>
    /// Sets the suggested folder name, unless the user entered one.
    /// </summary>
    internal void FollowSuggestion(string suggestion)
    {
        if (!IsFolderNameEdited)
        {
            _folderName = suggestion;
        }
    }

    internal WorkspaceCreationRepository ToCreationRepository()
    {
        if (IsRemoteOnly)
        {
            return new WorkspaceCreationRepository(
                _folderName.Trim(),
                string.Empty,
                _mergeTarget.Trim(),
                GitWorktreeService.DefaultRemote,
                BranchName.Trim())
            {
                CloneUrl = ClonesIntoWorkspace && CloneUrl is { } url
                    ? url
                    : throw new InvalidOperationException(
                        $"'{Name}' has no clone yet: {CloneProblem ?? "choose where to clone it."}"),
            };
        }

        return new WorkspaceCreationRepository(
            _folderName.Trim(),
            Repository!.Path,
            _mergeTarget.Trim(),
            Remote?.Name,
            BranchName.Trim());
    }
}
