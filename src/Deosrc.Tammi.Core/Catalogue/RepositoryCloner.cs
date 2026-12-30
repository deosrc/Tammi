using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// Clones a Remote-only Repository, making it a Local Repository.
/// </summary>
/// <remarks>
/// <para>
/// A clone in a Monitored Folder is found by the catalogue's scan. One anywhere else is added to the manually added
/// local repositories. Either way the catalogue is scanned again before <see cref="CloneAsync"/> returns, so the
/// repository is then a Local Repository, still listed once.
/// </para>
/// <para>
/// If the clone fails or is cancelled, the partial clone is removed, along with any parent folders created for it.
/// </para>
/// </remarks>
public sealed class RepositoryCloner(
    IGitCli git,
    ISettingsStore settingsStore,
    IRepositoryCatalogue catalogue,
    ILogger<RepositoryCloner>? logger = null,
    FoldersInUse? foldersInUse = null)
{
    private readonly ILogger _logger = logger ?? NullLogger<RepositoryCloner>.Instance;

    /// <summary>
    /// The URL <paramref name="repository"/> is cloned from over <paramref name="protocol"/>: the first such URL of its
    /// integration repositories.
    /// </summary>
    /// <returns>The URL, or <see langword="null"/> if no integration gives one.</returns>
    public static string? CloneUrlOf(RemoteOnlyRepository repository, CloneProtocol protocol)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return repository.IntegrationRepositories
            .SelectMany(integrationRepository => integrationRepository.CloneUrls)
            .FirstOrDefault(url => protocol == CloneProtocol.Https ? GitRemoteUrls.IsHttp(url) : GitRemoteUrls.IsSsh(url));
    }

    /// <summary>
    /// Returns why a clone can't go in <paramref name="folder"/>, or <see langword="null"/> if it can. It must be a full
    /// path, and not a file. It needn't exist yet: it's created with the clone.
    /// </summary>
    public static string? CheckParentFolder(string? folder)
    {
        folder = folder?.Trim();
        if (string.IsNullOrEmpty(folder))
        {
            return "Choose a parent folder.";
        }

        if (!Path.IsPathFullyQualified(folder))
        {
            return "The parent folder must be a full path.";
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(folder);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return $"The parent folder isn't a valid path. {ex.Message}";
        }

        return File.Exists(fullPath) ? $"'{folder}' is a file, not a folder." : null;
    }

    /// <summary>
    /// Returns why <paramref name="name"/> can't be the clone's folder name, or <see langword="null"/> if it can. It
    /// must be a folder name that's valid on every platform. Surrounding spaces are ignored, because they're removed.
    /// </summary>
    public static string? CheckFolderName(string? name)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return "Enter a folder name for the clone.";
        }

        if (name is "." or "..")
        {
            return "The folder name can't be '.' or '..'.";
        }

        if (FolderNames.ContainsInvalidCharacter(name))
        {
            return $"The folder name can't contain {string.Join(' ', FolderNames.InvalidCharacters)} or control "
                + "characters.";
        }

        if (name.EndsWith('.'))
        {
            return "The folder name can't end with a full stop, because Windows doesn't allow it.";
        }

        if (FolderNames.IsReservedOnWindows(name))
        {
            return $"'{name}' can't be a folder name on Windows, which reserves it for a device.";
        }

        return FolderNames.IsTooLong(name) ? "The folder name is too long." : null;
    }

    /// <summary>
    /// Returns why <paramref name="request"/> can't be cloned, or <see langword="null"/> if it can: its URL is blank,
    /// its parent folder or folder name can't be used, or its folder already exists, as a folder or a file.
    /// </summary>
    public static string? Check(RepositoryCloneRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Url))
        {
            return "There's no URL to clone from.";
        }

        if (CheckParentFolder(request.ParentFolder) is { } parentProblem)
        {
            return parentProblem;
        }

        if (CheckFolderName(request.FolderName) is { } nameProblem)
        {
            return nameProblem;
        }

        string path = request.Path;
        return Directory.Exists(path) || File.Exists(path) ? $"'{path}' already exists." : null;
    }

    /// <summary>
    /// The Monitored Folder <paramref name="path"/> is in, which finds it when the catalogue is scanned, or
    /// <see langword="null"/> if it's in none, so a clone there is added to the manually added local repositories.
    /// </summary>
    public static string? MonitoredFolderOf(string path, GitSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);
        return settings.MonitoredFolders.FirstOrDefault(folder => FileSystemPaths.IsSameOrInside(path, folder));
    }

    /// <summary>
    /// Clones the repository, adds it to the manually added local repositories if it isn't in a Monitored Folder, and
    /// scans the catalogue again.
    /// </summary>
    /// <param name="request">What to clone, and where to. It's checked first (see <see cref="Check"/>).</param>
    /// <param name="progress">Told git's progress lines, e.g. <c>Receiving objects:  40% (4/10)</c>.</param>
    /// <param name="cancellationToken">
    /// Stops the clone, and removes what it created. Once git has finished cloning, the repository is kept.
    /// </param>
    /// <returns>The clone's full path.</returns>
    /// <exception cref="RepositoryCloneException">
    /// The request can't be cloned, the clone failed, or it was cancelled but couldn't be removed again.
    /// </exception>
    /// <exception cref="OperationCanceledException">The clone was cancelled, and everything it created removed.</exception>
    public async Task<string> CloneAsync(
        RepositoryCloneRequest request,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Check(request) is { } problem)
        {
            throw new RepositoryCloneException(problem);
        }

        string path = FileSystemPaths.Normalize(request.Path);
        string parent = Path.GetDirectoryName(path)!;
        cancellationToken.ThrowIfCancellationRequested();

        // It isn't known until it's added to the catalogue, so it mustn't be taken for an orphaned folder before then.
        // A new parent folder is claimed with it, as holding it.
        using var claim = foldersInUse?.Claim(path);

        List<string> createdFolders;
        try
        {
            createdFolders = CreateFolder(parent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new RepositoryCloneException($"Couldn't create the parent folder '{parent}'. {ex.Message}", [], ex);
        }

        _logger.LogInformation("Cloning {Url} to {Path}.", GitCli.Redact([request.Url]), path);
        try
        {
            GitCommandResult result = await git.RunAsync(
                parent,
                ["clone", "--progress", "--", request.Url.Trim(), path],
                new GitCommandOptions
                {
                    ThrowOnError = false,
                    OnErrorLine = progress is null ? null : line => progress.Report(line.Trim()),
                },
                cancellationToken).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                GitSyncException failure = GitSyncErrors.Classify(GitSyncOperation.Clone, result);
                throw new RepositoryCloneException(failure.Message, RemoveCreated(path, createdFolders), failure);
            }

            // Git may have finished just as the user cancelled: they asked for no clone, so it's removed.
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException ex)
        {
            if (RemoveCreated(path, createdFolders) is { Count: > 0 } left)
            {
                throw new RepositoryCloneException("The clone was cancelled, but not all of it could be removed.", left, ex);
            }

            throw;
        }
        catch (GitNotInstalledException ex)
        {
            throw new RepositoryCloneException(ex.Message, RemoveCreated(path, createdFolders), ex);
        }

        // The repository is cloned: from here on it's kept, so nothing is cancelled.
        if (GitRepositoryReader.CheckFormat(path) is { } unsupported)
        {
            // It isn't added to the local repositories, but a Monitored Folder's scan still finds and reports it.
            await catalogue.RescanAsync(CancellationToken.None).ConfigureAwait(false);
            throw new RepositoryCloneException($"The repository was cloned to '{path}', but Tammi can't use it. {unsupported}");
        }

        if (MonitoredFolderOf(path, settingsStore.Current.Git) is null)
        {
            await settingsStore.UpdateAsync(settings => settings.Git.LocalRepositories.Contains(path, FileSystemPaths.Comparer)
                    ? settings
                    : settings with { Git = settings.Git with { LocalRepositories = [.. settings.Git.LocalRepositories, path] } })
                .ConfigureAwait(false);
        }

        await catalogue.RescanAsync(CancellationToken.None).ConfigureAwait(false);
        return path;
    }

    /// <summary>
    /// Creates <paramref name="folder"/> and any of its parents that don't exist.
    /// </summary>
    /// <returns>The folders created, deepest first.</returns>
    private static List<string> CreateFolder(string folder)
    {
        var missing = new List<string>();
        for (string? current = folder; current is not null && !Directory.Exists(current); current = Path.GetDirectoryName(current))
        {
            missing.Add(current);
        }

        Directory.CreateDirectory(folder);
        return missing;
    }

    /// <summary>
    /// Removes the partial clone at <paramref name="path"/>, then the parent folders created for it that are still
    /// empty.
    /// </summary>
    /// <returns>What couldn't be removed, for showing to the user.</returns>
    private List<string> RemoveCreated(string path, IReadOnlyList<string> createdFolders)
    {
        var problems = new List<string>();
        if (!TryDelete(() => FileSystemDeletion.DeleteFolder(path), out string? error))
        {
            _logger.LogWarning("Couldn't remove the partial clone {Path}: {Error}", path, error);
            problems.Add($"Couldn't remove the partial clone '{path}'. {error}");
            return problems;
        }

        foreach (string folder in createdFolders)
        {
            try
            {
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                {
                    Directory.Delete(folder);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning("Couldn't remove the folder {Folder} created for a clone: {Error}", folder, ex.Message);
                problems.Add($"Couldn't remove the folder '{folder}', created for the clone. {ex.Message}");
                break;
            }
        }

        return problems;
    }

    /// <summary>
    /// Runs <paramref name="delete"/>, trying again a few times: git's files can still be in use for a moment after a
    /// cancelled clone's process is killed, especially on Windows.
    /// </summary>
    private static bool TryDelete(Action delete, out string? error)
    {
        const int attempts = 5;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                delete();
                error = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == attempts)
                {
                    error = ex.Message;
                    return false;
                }

                Thread.Sleep(TimeSpan.FromMilliseconds(200 * attempt));
            }
        }
    }
}
