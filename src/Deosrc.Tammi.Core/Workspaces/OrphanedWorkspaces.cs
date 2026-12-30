using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// Finds and deletes orphaned folders: folders in the default workspaces folder
/// (<see cref="GeneralSettings.DefaultWorkspaceParentFolder"/>) that Tammi doesn't know.
/// </summary>
/// <remarks>
/// <para>
/// A folder isn't orphaned if it is, or holds, a known workspace's folder, the local repository of one of its
/// worktrees, a Monitored Folder, a manually added local repository, a repository a Monitored Folder's scan finds, a
/// folder Tammi is filling (see <see cref="FoldersInUse"/>) or the app's data folder. Hidden folders and links are
/// left out too. Nothing is listed while the list of workspaces can't be read, as every workspace would look orphaned.
/// </para>
/// </remarks>
public sealed class OrphanedWorkspaces(
    IWorkspaceStore store,
    ISettingsStore settingsStore,
    IAppPaths appPaths,
    IGitWorktreeService worktrees,
    IGitRepositoryReader reader,
    FoldersInUse foldersInUse,
    ILogger<OrphanedWorkspaces>? logger = null)
{
    private static readonly EnumerationOptions FolderOptions = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    private readonly ILogger _logger = logger ?? NullLogger<OrphanedWorkspaces>.Instance;

    /// <summary>
    /// Lists the orphaned folders' full paths, in name order.
    /// </summary>
    public async Task<IReadOnlyList<string>> FindAsync(CancellationToken cancellationToken = default)
    {
        var workspaces = await store.ListAsync(cancellationToken).ConfigureAwait(false);
        if (store.IndexProblem is not null)
        {
            return [];
        }

        return await Task.Run(() => Find(workspaces, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Works out what deleting orphaned folders would remove. A folder that isn't orphaned any more is left out.
    /// </summary>
    public async Task<IReadOnlyList<OrphanedFolderPlan>> PlanAsync(
        IEnumerable<string> folders,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folders);
        var orphaned = await FindAsync(cancellationToken).ConfigureAwait(false);
        var selected = orphaned.Intersect(folders, FileSystemPaths.Comparer).ToList();
        return await Task.Run(() => selected.Select(Plan).ToList(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deletes folders as planned, once the user has confirmed. Worktrees are removed from their repositories, keeping
    /// their branches. A folder that can't be deleted doesn't stop the others.
    /// </summary>
    public async Task<IReadOnlyList<OrphanedFolderDeletionResult>> DeleteAsync(
        IEnumerable<OrphanedFolderPlan> plans,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plans);
        var results = new List<OrphanedFolderDeletionResult>();
        foreach (var plan in plans)
        {
            string? error;
            try
            {
                error = await DeleteAsync(plan, cancellationToken).ConfigureAwait(false);
            }
            catch (WorktreeChangedException)
            {
                error = "A worktree has changes it didn't have before. Check it again.";
            }
            catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
            {
                error = ex.Message;
            }

            if (error is null)
            {
                _logger.LogInformation("Deleted the orphaned folder {Folder}.", plan.Path);
            }
            else
            {
                _logger.LogWarning("Couldn't delete the orphaned folder {Folder}: {Problem}", plan.Path, error);
            }

            results.Add(new OrphanedFolderDeletionResult(plan.Path, error));
        }

        return results;
    }

    private async Task<string?> DeleteAsync(OrphanedFolderPlan plan, CancellationToken cancellationToken)
    {
        // It may have been added to Tammi since it was checked.
        var orphaned = await FindAsync(cancellationToken).ConfigureAwait(false);
        if (!orphaned.Contains(plan.Path, FileSystemPaths.Comparer))
        {
            return "It isn't an orphaned folder any more, so it was left alone.";
        }

        var confirmed = plan.Entries.ToHashSet(FileSystemPaths.Comparer);
        if (EntryNames(plan.Path).FirstOrDefault(name => !confirmed.Contains(name)) is { } added)
        {
            return $"'{added}' was added to it since it was checked. Check it again.";
        }

        foreach (var worktree in plan.Worktrees)
        {
            // Only the worktrees the user was warned about are forced. A clean one that has changed since is kept.
            await worktrees.RemoveWorktreeAsync(
                worktree.LocalRepositoryPath,
                worktree.Path,
                force: worktree.NeedsConfirmation,
                cancellationToken).ConfigureAwait(false);
        }

        // Tammi's own folder goes last, so a folder that's only partly deleted can still be recognised.
        await Task.Run(
            () => FileSystemDeletion.DeleteFolder(plan.Path, last: Workspace.MetadataFolderName),
            cancellationToken).ConfigureAwait(false);
        return null;
    }

    private IReadOnlyList<string> Find(IReadOnlyList<WorkspaceListing> workspaces, CancellationToken cancellationToken)
    {
        var settings = settingsStore.Current;
        var parent = new DirectoryInfo(FileSystemPaths.Normalize(settings.General.DefaultWorkspaceParentFolder));
        var known = workspaces
            .SelectMany(listing => (listing.Workspace?.Repositories ?? [])
                .Select(repository => repository.LocalRepositoryPath)
                .Prepend(listing.Folder))
            .Concat(settings.Git.MonitoredFolders)
            .Concat(settings.Git.LocalRepositories)
            .Concat(foldersInUse.Paths)
            .Append(appPaths.DataDirectory)
            .Select(ResolveLinks)
            .ToList();
        var monitored = settings.Git.MonitoredFolders.Select(ResolveLinks).ToList();

        try
        {
            if (!parent.Exists)
            {
                return [];
            }

            var orphaned = new List<string>();
            foreach (var folder in parent.EnumerateDirectories("*", FolderOptions))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (folder.LinkTarget is not null || folder.Name.StartsWith('.'))
                {
                    continue;
                }

                var path = ResolveLinks(folder.FullName);
                if (known.Any(other => FileSystemPaths.IsSameOrInside(other, path)))
                {
                    continue;
                }

                // Repositories found by scanning a Monitored Folder are in the Repository Catalogue.
                if (monitored.Any(other => FileSystemPaths.IsSameOrInside(path, other))
                    && RepositoryScanner.FindRepositories(folder.FullName, cancellationToken).Count > 0)
                {
                    continue;
                }

                orphaned.Add(folder.FullName);
            }

            return [.. orphaned.OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Couldn't look for orphaned folders in {Folder}.", parent.FullName);
            return [];
        }
    }

    // The same folder can be reached through links, e.g. when the workspaces folder is one.
    private static string ResolveLinks(string path)
    {
        path = FileSystemPaths.Normalize(path);
        var root = Path.GetPathRoot(path)!;
        var resolved = root;
        foreach (var name in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            resolved = Path.Combine(resolved, name);
            try
            {
                if (new DirectoryInfo(resolved).ResolveLinkTarget(returnFinalTarget: true) is { } target)
                {
                    resolved = FileSystemPaths.Normalize(target.FullName);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // It doesn't exist, or the link can't be followed: compare it as it's written.
            }
        }

        return resolved;
    }

    private static IEnumerable<string> EntryNames(string folder) =>
        new DirectoryInfo(folder).EnumerateFileSystemInfos().Select(entry => entry.Name);

    private OrphanedFolderPlan Plan(string folder)
    {
        var found = new List<WorktreeToDelete>();
        var clones = new List<string>();
        List<string> entries = [];
        try
        {
            entries = [.. EntryNames(folder)];
            var candidates = new DirectoryInfo(folder).EnumerateDirectories()
                .Where(directory => directory.LinkTarget is null)
                .Select(directory => directory.FullName)
                .Prepend(folder);
            foreach (var path in candidates)
            {
                var check = worktrees.CheckWorktree(path);
                if (check.Health is not (WorktreeHealth.NotAWorktree or WorktreeHealth.Missing))
                {
                    found.Add(Describe(check));
                }
                else if (RepositoryScanner.Inspect(path) == RepositoryFolderKind.Repository)
                {
                    clones.Add(path);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Deleting it then fails or stops, as its entries aren't all listed.
            _logger.LogWarning(ex, "Couldn't check the orphaned folder {Folder}.", folder);
        }

        return new OrphanedFolderPlan(folder) { Worktrees = found, Clones = clones, Entries = entries };
    }

    private WorktreeToDelete Describe(WorktreeCheck check)
    {
        // RepositoryPath is known for every worktree health other than Missing and NotAWorktree.
        var worktree = new WorktreeToDelete(check.Path, check.Health, check.RepositoryPath!);
        if (check.Health is not (WorktreeHealth.Healthy or WorktreeHealth.Moved))
        {
            return worktree with
            {
                Problem = $"It's disconnected from its local repository '{check.RepositoryPath}', so it can't be "
                    + "checked for changes.",
            };
        }

        try
        {
            return worktree with { Status = reader.ReadStatus(check.Path) };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return worktree with { Problem = $"It couldn't be checked for changes. {ex.Message}" };
        }
    }
}
