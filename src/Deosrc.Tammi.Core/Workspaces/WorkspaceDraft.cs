using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;
using Deosrc.Tammi.Core.Settings;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// The choices made so far in the Create Workspace flow: the tasks, the workspace's name, its folder's name and parent
/// folder, then the repositories and the branch to create in them.
/// </summary>
/// <remarks>
/// <para>
/// The folder name follows the tasks (see <see cref="WorkspaceFolderNames.Suggest"/>) until the user edits it. With no
/// suggestion from the tasks, it follows the name the user entered instead.
/// </para>
/// <para>
/// The name follows the tasks too (see <see cref="WorkspaceNames.Suggest"/>) until the user edits it. When the template
/// can't be filled in from the tasks (e.g. there are several), it follows the folder name instead.
/// </para>
/// <para>
/// Clearing either makes it follow again the next time what it follows changes, but doesn't fill it in straight away,
/// so the user can type over it.
/// </para>
/// <para>
/// The branch name follows the tasks and the name (see <see cref="WorkspaceBranchNames.Suggest"/>) in the same way, and
/// so do the repositories' folder names (see <see cref="WorktreeFolderNames.Suggest"/>).
/// </para>
/// <para>
/// The checks look at the disk each time they're read, so they see folders created since the last check.
/// </para>
/// </remarks>
public sealed class WorkspaceDraft
{
    private readonly List<TaskInfo> _tasks = [];
    private readonly List<WorkspaceDraftRepository> _repositories = [];
    private readonly HashSet<TaskReference> _tasksWithRepositoriesChosen = [];
    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private readonly WorkspaceFolderNameFormat _folderNameFormat;
    private readonly string _nameTemplate;
    private string _name = string.Empty;
    private string _folderName = string.Empty;
    private string _branchName = string.Empty;
    private IReadOnlyList<WorkspaceRepository> _existingRepositories = [];

    /// <param name="parentFolder">
    /// The parent folder to start with, usually the Default Workspace Parent Folder setting.
    /// </param>
    /// <param name="folderNameFormat">
    /// How the suggested folder name is written. The default when <see langword="null"/>.
    /// </param>
    /// <param name="nameTemplate">
    /// The template the name is suggested from (see <see cref="WorkspaceNames.Suggest"/>). The default when
    /// <see langword="null"/>.
    /// </param>
    public WorkspaceDraft(
        string parentFolder,
        WorkspaceFolderNameFormat? folderNameFormat = null,
        string? nameTemplate = null)
    {
        ArgumentNullException.ThrowIfNull(parentFolder);
        ParentFolder = parentFolder;
        _folderNameFormat = folderNameFormat ?? new WorkspaceFolderNameFormat();
        _nameTemplate = nameTemplate ?? GeneralSettings.DefaultWorkspaceNameTemplate;
    }

    /// <summary>
    /// Starts a draft from an existing workspace, to change its tasks and add repositories (see
    /// <see cref="WorkspaceEditor"/>).
    /// </summary>
    /// <remarks>
    /// The workspace's own repositories are kept in <see cref="ExistingRepositories"/>: they count as chosen, so they
    /// can't be added again and their folder names are taken. Its tasks don't choose repositories again, so only tasks
    /// added since do. Once the workspace has repositories, the branch is theirs and can't be changed.
    /// </remarks>
    /// <param name="workspace">The workspace to edit.</param>
    /// <param name="tasks">
    /// The workspace's tasks as read from their sources, in the order the workspace lists them. A task that couldn't be
    /// read can be given with only its key as its title.
    /// </param>
    public static WorkspaceDraft ForEditing(
        Workspace workspace,
        IReadOnlyList<TaskInfo> tasks,
        WorkspaceFolderNameFormat? folderNameFormat = null,
        string? nameTemplate = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(tasks);
        var draft = new WorkspaceDraft(
            Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(workspace.Folder)) ?? workspace.Folder,
            folderNameFormat,
            nameTemplate)
        {
            IsEditing = true,
        };
        draft.Name = workspace.Name;
        draft.FolderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(workspace.Folder));
        foreach (var task in tasks)
        {
            draft._tasks.Add(task);
            draft._tasksWithRepositoriesChosen.Add(task.Reference);
        }

        draft._existingRepositories = workspace.Repositories;
        draft.BranchName = workspace.Repositories.Select(repository => repository.Branch).FirstOrDefault()
            ?? draft.SuggestedBranchName
            ?? string.Empty;
        draft.IsBranchNameEdited = workspace.Repositories.Count > 0;
        return draft;
    }

    /// <summary>
    /// Whether the draft changes an existing workspace (see <see cref="ForEditing"/>).
    /// </summary>
    public bool IsEditing { get; private init; }

    /// <summary>
    /// The repositories the workspace being edited already has. They can't be removed or added again.
    /// </summary>
    public IReadOnlyList<WorkspaceRepository> ExistingRepositories => _existingRepositories;

    /// <summary>
    /// Whether the <see cref="BranchName"/> is the workspace's own and can't be changed, because the workspace being
    /// edited already has repositories on it.
    /// </summary>
    public bool IsBranchFixed => _existingRepositories.Count > 0;

    /// <summary>
    /// Whether the repository is one of the <see cref="ExistingRepositories"/>.
    /// </summary>
    public bool IsExistingRepository(CatalogueRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return _existingRepositories.Any(existing => IsSamePath(existing.LocalRepositoryPath, repository.Path));
    }

    /// <summary>
    /// Whether the Remote-only Repository is cloned into the workspace being edited already.
    /// </summary>
    public bool IsExistingRepository(RemoteOnlyRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return _existingRepositories.Any(existing => existing.CloneUrl is { } url && IsSameRepository(repository, url));
    }

    private static bool IsSameRepository(RemoteOnlyRepository repository, string url) =>
        repository.IntegrationRepositories
            .SelectMany(integrationRepository => integrationRepository.CloneUrls)
            .Any(cloneUrl => GitRemoteUrls.IsSameRepository(cloneUrl, url));

    private static bool IsSamePath(string a, string b) => PathComparer.Equals(
        Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b));

    /// <summary>
    /// The chosen tasks, in the order they were chosen. A workspace can have none, and can mix tasks from any sources.
    /// </summary>
    public IReadOnlyList<TaskInfo> Tasks => _tasks;

    /// <summary>
    /// The workspace's name, as entered or suggested. Setting it to anything but blank stops it following its
    /// suggestion, and clearing it makes it follow again.
    /// </summary>
    public string Name
    {
        get => _name;
        set
        {
            _name = value ?? string.Empty;
            IsNameEdited = !string.IsNullOrWhiteSpace(_name);
            FollowSuggestions(name: false, folderName: true);
        }
    }

    /// <summary>
    /// Whether the user entered the <see cref="Name"/>, rather than it being suggested.
    /// </summary>
    public bool IsNameEdited { get; private set; }

    /// <summary>
    /// The name suggested from the chosen tasks, or <see langword="null"/> if the template can't be filled in from them.
    /// The name then follows the folder name.
    /// </summary>
    public string? SuggestedName => WorkspaceNames.Suggest(_tasks, _nameTemplate);

    /// <summary>
    /// The Workspace Folder's name, as entered or suggested. Setting it to anything but blank stops it following its
    /// suggestion, and clearing it makes it follow again.
    /// </summary>
    public string FolderName
    {
        get => _folderName;
        set
        {
            _folderName = value ?? string.Empty;
            IsFolderNameEdited = !string.IsNullOrWhiteSpace(_folderName);
            FollowSuggestions(name: true, folderName: false);
        }
    }

    /// <summary>
    /// Whether the user entered the <see cref="FolderName"/>, rather than it being suggested.
    /// </summary>
    public bool IsFolderNameEdited { get; private set; }

    /// <summary>
    /// The folder name suggested from the chosen tasks, or <see langword="null"/> if there's none. The folder name then
    /// follows the name, if the user entered one.
    /// </summary>
    public string? SuggestedFolderName => WorkspaceFolderNames.Suggest(_tasks, _folderNameFormat);

    /// <summary>
    /// The folder the Workspace Folder is created in, as entered.
    /// </summary>
    public string ParentFolder { get; set; }

    /// <summary>
    /// Why the <see cref="Name"/> can't be used, or <see langword="null"/> if it can.
    /// </summary>
    public string? NameProblem => WorkspaceNames.Validate(_name);

    /// <summary>
    /// Why the <see cref="FolderName"/> can't be used, or <see langword="null"/> if it can.
    /// </summary>
    public string? FolderNameProblem => WorkspaceFolderNames.Validate(_folderName);

    /// <summary>
    /// Why the <see cref="ParentFolder"/> can't be used, or <see langword="null"/> if it can. It needn't exist yet.
    /// </summary>
    public string? ParentFolderProblem => ValidateParentFolder(ParentFolder, out _);

    /// <summary>
    /// The Workspace Folder's full path, <c>&lt;parent folder&gt;/&lt;folder name&gt;</c>, or <see langword="null"/>
    /// while the folder name or parent folder can't be used.
    /// </summary>
    public string? Folder =>
        FolderNameProblem is null && ValidateParentFolder(ParentFolder, out string? parent) is null
            ? Path.Combine(parent!, _folderName.Trim())
            : null;

    /// <summary>
    /// Why the Workspace Folder can't be created, e.g. it already exists, or <see langword="null"/> if it can. While
    /// the folder name or parent folder can't be used, this is <see langword="null"/> too: see their own problems.
    /// </summary>
    public string? FolderProblem => Folder is { } folder && (Directory.Exists(folder) || File.Exists(folder))
        ? $"'{folder}' already exists. Choose another folder name or parent folder."
        : null;

    /// <summary>
    /// Whether the parent folder doesn't exist yet, so creating the workspace creates it too.
    /// </summary>
    public bool ParentFolderIsNew =>
        ValidateParentFolder(ParentFolder, out string? parent) is null && !Directory.Exists(parent);

    /// <summary>
    /// Whether the name, folder name and parent folder can be used, so the flow can go on to the repositories.
    /// </summary>
    public bool IsLocationValid => NameProblem is null && Folder is not null && FolderProblem is null;

    /// <summary>
    /// The chosen repositories, in the order they were chosen.
    /// </summary>
    public IReadOnlyList<WorkspaceDraftRepository> Repositories => _repositories;

    /// <summary>
    /// The branch to create in every repository, as entered or suggested. Setting it to anything but blank stops it
    /// following the suggestion, and clearing it makes it follow again the next time the tasks or name change.
    /// </summary>
    public string BranchName
    {
        get => _branchName;
        set
        {
            SetBranchName(value ?? string.Empty);
            IsBranchNameEdited = !string.IsNullOrWhiteSpace(_branchName);
        }
    }

    /// <summary>
    /// Whether the user entered the <see cref="BranchName"/>.
    /// </summary>
    public bool IsBranchNameEdited { get; private set; }

    /// <summary>
    /// The branch name suggested for the chosen tasks and name, or <see langword="null"/> if there's none.
    /// </summary>
    public string? SuggestedBranchName => WorkspaceBranchNames.Suggest(_tasks, _name);

    /// <summary>
    /// Whether the repository is chosen.
    /// </summary>
    public bool ContainsRepository(CatalogueRepository repository) =>
        FindRepository(repository) is not null || IsExistingRepository(repository);

    /// <summary>
    /// Whether the Remote-only Repository is chosen.
    /// </summary>
    public bool ContainsRepository(RemoteOnlyRepository repository) =>
        FindRepository(repository) is not null || IsExistingRepository(repository);

    /// <summary>
    /// Returns the chosen repository for a catalogue entry, or <see langword="null"/> if it isn't chosen.
    /// </summary>
    public WorkspaceDraftRepository? FindRepository(CatalogueRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return _repositories.Find(chosen => chosen.Repository is { } local && PathComparer.Equals(local.Path, repository.Path));
    }

    /// <summary>
    /// Returns the chosen repository for a Remote-only Repository, or <see langword="null"/> if it isn't chosen.
    /// </summary>
    public WorkspaceDraftRepository? FindRepository(RemoteOnlyRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return _repositories.Find(chosen =>
            chosen.RemoteOnlyRepository is { } remoteOnly && remoteOnly.Key == repository.Key);
    }

    /// <summary>
    /// Chooses a repository. Its folder name is suggested; call <see cref="WorkspaceDraftRepository.LoadAsync"/> to
    /// find its merge target.
    /// </summary>
    /// <returns>The chosen repository, or <see langword="null"/> if it was chosen already.</returns>
    public WorkspaceDraftRepository? AddRepository(CatalogueRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (ContainsRepository(repository))
        {
            return null;
        }

        var chosen = new WorkspaceDraftRepository(this, repository);
        _repositories.Add(chosen);
        FollowFolderNameSuggestions();
        return chosen;
    }

    /// <summary>
    /// Chooses a Remote-only Repository. The user then chooses to clone it outside the workspace (see
    /// <see cref="ReplaceWithClone"/>) or into it (see <see cref="WorkspaceDraftRepository.ClonesIntoWorkspace"/>).
    /// </summary>
    /// <returns>The chosen repository, or <see langword="null"/> if it was chosen already.</returns>
    public WorkspaceDraftRepository? AddRepository(RemoteOnlyRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (ContainsRepository(repository))
        {
            return null;
        }

        var chosen = new WorkspaceDraftRepository(this, repository);
        _repositories.Add(chosen);
        FollowFolderNameSuggestions();
        return chosen;
    }

    /// <summary>
    /// Replaces a chosen Remote-only Repository with its clone, once it's been cloned outside the workspace and is a
    /// Local Repository, keeping its place, the tasks it was chosen for and the choices the user made for it. Call
    /// <see cref="WorkspaceDraftRepository.LoadAsync"/> on the result to find its merge target.
    /// </summary>
    /// <param name="remoteOnly">The chosen Remote-only Repository.</param>
    /// <param name="clone">The Local Repository it's now, from the Repository Catalogue.</param>
    /// <returns>
    /// The chosen Local Repository, or <see langword="null"/> if <paramref name="remoteOnly"/> isn't chosen (any more).
    /// </returns>
    public WorkspaceDraftRepository? ReplaceWithClone(WorkspaceDraftRepository remoteOnly, CatalogueRepository clone)
    {
        ArgumentNullException.ThrowIfNull(remoteOnly);
        ArgumentNullException.ThrowIfNull(clone);
        int index = _repositories.IndexOf(remoteOnly);
        if (index < 0 || !remoteOnly.IsRemoteOnly)
        {
            return null;
        }

        if (FindRepository(clone) is not null || IsExistingRepository(clone))
        {
            _repositories.RemoveAt(index);
            FollowFolderNameSuggestions();
            return FindRepository(clone);
        }

        var chosen = new WorkspaceDraftRepository(this, clone);
        chosen.TakeChoicesFrom(remoteOnly);
        _repositories[index] = chosen;
        FollowFolderNameSuggestions();
        return chosen;
    }

    /// <summary>
    /// Chooses the repositories the tasks belong to (see <see cref="TaskInfo.RepositoryUrl"/>), and removes those it
    /// chose for tasks that are no longer chosen. Call it when the repository step is shown.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A task's repository is the Local Repository with a remote matching its URL. When several clones match, the one
    /// whose fetched remote matches is preferred. Nothing is added when one of them is already chosen. A task whose
    /// repository has no clone yet chooses the Remote-only Repository with a clone URL matching its URL.
    /// </para>
    /// <para>
    /// Each task's repository is chosen only once, so a repository the user removes stays removed.
    /// </para>
    /// </remarks>
    /// <param name="catalogue">The Repository Catalogue's Local Repositories.</param>
    /// <param name="remoteOnly">The Repository Catalogue's Remote-only Repositories.</param>
    /// <returns>The repositories it chose, so their merge targets can be loaded.</returns>
    public IReadOnlyList<WorkspaceDraftRepository> ChooseTaskRepositories(
        IReadOnlyList<CatalogueRepository> catalogue,
        IReadOnlyList<RemoteOnlyRepository>? remoteOnly = null)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        remoteOnly ??= [];

        // Repositories chosen only for tasks that have since been removed.
        _tasksWithRepositoriesChosen.RemoveWhere(task => !ContainsTask(task));
        bool removed = _repositories.RemoveAll(repository =>
            repository.ChosenForTasks.Count > 0 && !repository.ChosenForTasks.Any(ContainsTask)) > 0;

        var added = new List<WorkspaceDraftRepository>();
        foreach (var task in _tasks)
        {
            if (task.RepositoryUrl is not { } url || !_tasksWithRepositoriesChosen.Add(task.Reference))
            {
                continue;
            }

            var matches = catalogue
                .Where(repository => repository.Remotes.Any(remote => GitRemoteUrls.IsSameRepository(remote.Url, url.ToString())))
                .ToList();
            if (matches.Exists(IsExistingRepository))
            {
                continue;
            }

            if (_repositories.Find(chosen => chosen.Repository is { } local
                    && matches.Exists(match => PathComparer.Equals(match.Path, local.Path)))
                is { } alreadyChosen)
            {
                if (alreadyChosen.ChosenForTasks.Count > 0)
                {
                    alreadyChosen.AddChosenForTask(task.Reference);
                }

                continue;
            }

            if (matches.Count == 0)
            {
                if (ChooseRemoteOnlyRepository(task.Reference, url.ToString(), remoteOnly) is { } chosenRemoteOnly)
                {
                    added.Add(chosenRemoteOnly);
                }

                continue;
            }

            var match = matches.Find(repository =>
                    WorkspaceDraftRepository.ChooseRemote(repository) is { } remote
                    && GitRemoteUrls.IsSameRepository(remote.Url, url.ToString()))
                ?? matches[0];
            var chosen = new WorkspaceDraftRepository(this, match);
            chosen.AddChosenForTask(task.Reference);
            _repositories.Add(chosen);
            added.Add(chosen);
        }

        if (removed || added.Count > 0)
        {
            FollowFolderNameSuggestions();
        }

        return added;
    }

    /// <summary>
    /// Chooses the Remote-only Repository a task belongs to, if there's one and it isn't chosen already.
    /// </summary>
    /// <returns>The repository it chose, or <see langword="null"/>.</returns>
    private WorkspaceDraftRepository? ChooseRemoteOnlyRepository(
        TaskReference task,
        string url,
        IReadOnlyList<RemoteOnlyRepository> remoteOnly)
    {
        if (remoteOnly.FirstOrDefault(repository => IsSameRepository(repository, url)) is not { } match
            || IsExistingRepository(match))
        {
            return null;
        }

        if (FindRepository(match) is { } alreadyChosen)
        {
            if (alreadyChosen.ChosenForTasks.Count > 0)
            {
                alreadyChosen.AddChosenForTask(task);
            }

            return null;
        }

        var chosen = new WorkspaceDraftRepository(this, match);
        chosen.AddChosenForTask(task);
        _repositories.Add(chosen);
        return chosen;
    }

    /// <summary>
    /// Removes a chosen repository.
    /// </summary>
    /// <returns>Whether it was chosen.</returns>
    public bool RemoveRepository(CatalogueRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return FindRepository(repository) is { } chosen && RemoveRepository(chosen);
    }

    /// <summary>
    /// Removes a chosen Remote-only Repository.
    /// </summary>
    /// <returns>Whether it was chosen.</returns>
    public bool RemoveRepository(RemoteOnlyRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return FindRepository(repository) is { } chosen && RemoveRepository(chosen);
    }

    /// <summary>
    /// Removes a chosen repository.
    /// </summary>
    /// <returns>Whether it was chosen.</returns>
    public bool RemoveRepository(WorkspaceDraftRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (!_repositories.Remove(repository))
        {
            return false;
        }

        FollowFolderNameSuggestions();
        return true;
    }

    /// <summary>
    /// Why the <see cref="BranchName"/> can't be used, or <see langword="null"/> if it might. Git has the final say on
    /// a branch name (see <see cref="Git.IGitWorktreeService.IsValidBranchNameAsync"/>).
    /// </summary>
    public string? BranchNameProblem => string.IsNullOrWhiteSpace(_branchName) ? "Enter a branch name." : null;

    /// <summary>
    /// Whether the repositories and branch can be used as far as the draft can tell, so the workspace can be created.
    /// <see cref="WorkspaceCreator.CheckAsync"/> checks the rest, such as whether git accepts the branch names.
    /// </summary>
    public bool IsRepositoriesValid =>
        (BranchNameProblem is null || IsEditing || _repositories.Count > 0)
        && _repositories.TrueForAll(repository =>
            repository.FolderNameProblem is null
            && repository.BranchNameProblem is null
            && repository.CloneProblem is null
            && !repository.IsLoading
            && repository.MergeTarget.Trim().Length > 0);

    /// <summary>
    /// The request to create the workspace as drafted.
    /// </summary>
    /// <exception cref="InvalidOperationException">The folder name or parent folder can't be used.</exception>
    public WorkspaceCreationRequest ToCreationRequest() => new()
    {
        Name = _name.Trim(),
        Folder = Folder ?? throw new InvalidOperationException("The workspace's folder name or location isn't valid."),
        Tasks = [.. _tasks.Select(task => task.Reference)],
        BranchName = _branchName.Trim(),
        Repositories = [.. _repositories.Select(repository => repository.ToCreationRepository())],
    };

    /// <summary>
    /// The request to edit the workspace as drafted.
    /// </summary>
    /// <exception cref="InvalidOperationException">The draft isn't of an existing workspace.</exception>
    public WorkspaceEditRequest ToEditRequest()
    {
        if (!IsEditing)
        {
            throw new InvalidOperationException("The draft isn't of an existing workspace.");
        }

        return new WorkspaceEditRequest
        {
            Tasks = [.. _tasks.Select(task => task.Reference)],
            BranchName = _branchName.Trim(),
            AddedRepositories = [.. _repositories.Select(repository => repository.ToCreationRepository())],
        };
    }

    /// <summary>
    /// Whether the task is chosen.
    /// </summary>
    public bool ContainsTask(TaskReference task) => _tasks.Exists(chosen => chosen.Reference == task);

    /// <summary>
    /// Chooses a task.
    /// </summary>
    /// <returns>Whether it was added, i.e. it wasn't chosen already.</returns>
    public bool AddTask(TaskInfo task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (ContainsTask(task.Reference))
        {
            return false;
        }

        _tasks.Add(task);
        FollowTasks();
        return true;
    }

    /// <summary>
    /// Removes a chosen task.
    /// </summary>
    /// <returns>Whether it was chosen.</returns>
    public bool RemoveTask(TaskReference task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (_tasks.RemoveAll(chosen => chosen.Reference == task) == 0)
        {
            return false;
        }

        FollowTasks();
        return true;
    }

    private void FollowTasks() => FollowSuggestions(name: true, folderName: true);

    /// <summary>
    /// Updates the names that follow their suggestions, after the tasks or a name changed.
    /// </summary>
    /// <remarks>
    /// The folder name is updated first, since an unedited name can follow it. The folder name only follows the name
    /// when the user entered the name, so neither follows the other in a loop.
    /// </remarks>
    /// <param name="name">Whether to update the name, which is <see langword="false"/> when the user just set it.</param>
    /// <param name="folderName">Whether to update the folder name, likewise.</param>
    private void FollowSuggestions(bool name, bool folderName)
    {
        if (folderName && !IsFolderNameEdited)
        {
            _folderName = SuggestedFolderName
                ?? (IsNameEdited ? WorkspaceFolderNames.FromTitle(_name, _folderNameFormat) : null)
                ?? string.Empty;
        }

        if (name && !IsNameEdited)
        {
            _name = SuggestedName ?? _folderName.Trim();
        }

        if (!IsBranchNameEdited)
        {
            SetBranchName(SuggestedBranchName ?? string.Empty);
        }
    }

    /// <summary>
    /// Sets the branch name, and the branch of each repository that has the same one, so they keep following it.
    /// </summary>
    private void SetBranchName(string value)
    {
        string previous = _branchName;
        _branchName = value;
        foreach (var repository in _repositories.Where(repository => repository.BranchName == previous))
        {
            repository.BranchName = value;
        }
    }

    /// <summary>
    /// Updates the folder names that follow their suggestions, after the repositories or a folder name changed.
    /// </summary>
    /// <param name="except">A repository whose folder name the user just cleared, so it isn't filled in again yet.</param>
    internal void FollowFolderNameSuggestions(WorkspaceDraftRepository? except = null)
    {
        // The workspace's own repositories come first, with the names they have, so the new ones don't clash.
        var suggestions = WorktreeFolderNames.Suggest(
        [
            .. _existingRepositories.Select(repository => (
                repository.FolderName, (string?)null, (string?)repository.FolderName)),
            .. _repositories.Select(repository => (
                repository.Name,
                repository.Owner,
                repository.IsFolderNameEdited ? repository.FolderName.Trim() : null)),
        ]);
        for (int i = 0; i < _repositories.Count; i++)
        {
            if (_repositories[i] != except)
            {
                _repositories[i].FollowSuggestion(suggestions[_existingRepositories.Count + i]);
            }
        }
    }

    /// <summary>
    /// Returns why a parent folder can't be used, or <see langword="null"/> with its full, tidied path.
    /// </summary>
    private static string? ValidateParentFolder(string? folder, out string? fullPath)
    {
        fullPath = null;
        folder = folder?.Trim();
        if (string.IsNullOrEmpty(folder))
        {
            return "Choose a parent folder.";
        }

        if (!Path.IsPathFullyQualified(folder))
        {
            return "The parent folder must be a full path.";
        }

        try
        {
            fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return $"The parent folder isn't a valid path. {ex.Message}";
        }

        if (File.Exists(fullPath))
        {
            fullPath = null;
            return $"'{folder}' is a file, not a folder.";
        }

        return null;
    }
}
