namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Reads and changes a repository's local hooks: the scripts in its hooks folder that git runs, e.g. after a checkout.
/// They aren't part of the repository's commits, and every worktree of the repository shares them.
/// </summary>
public interface IGitHooks
{
    /// <summary>
    /// Finds where git looks for a repository's hooks: <c>core.hooksPath</c> if it's set, otherwise the repository's
    /// own hooks folder, which is shared by all its worktrees.
    /// </summary>
    /// <param name="repositoryPath">The repository, or one of its worktrees.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <exception cref="GitNotInstalledException">Git can't be found.</exception>
    /// <exception cref="GitCommandException">Git couldn't read the repository.</exception>
    Task<GitHooksFolder> GetFolderAsync(string repositoryPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the hooks in a hooks folder, in alphabetical order. Files that aren't hooks git runs (such as git's
    /// <c>.sample</c> files) are left out. A missing folder has no hooks.
    /// </summary>
    /// <exception cref="IOException">The folder couldn't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder couldn't be read.</exception>
    IReadOnlyList<GitHook> List(string folder);

    /// <summary>
    /// Reads a hook's script.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="name"/> isn't a hook git runs.</exception>
    /// <exception cref="IOException">The hook couldn't be read, e.g. because it's been deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">The hook couldn't be read.</exception>
    string Read(string folder, string name);

    /// <summary>
    /// Saves a hook's script, creating the hook (and the folder) if it doesn't exist, and makes it executable so git
    /// runs it. Line endings are saved as line feeds, which every shell reads, including Git for Windows' shell.
    /// </summary>
    /// <returns>The saved hook.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> isn't a hook git runs.</exception>
    /// <exception cref="IOException">The hook couldn't be saved.</exception>
    /// <exception cref="UnauthorizedAccessException">The hook couldn't be saved.</exception>
    GitHook Write(string folder, string name, string script);

    /// <summary>
    /// Makes a hook executable, so git runs it. Nothing changes on Windows, where git runs every hook.
    /// </summary>
    /// <returns>The hook.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> isn't a hook git runs.</exception>
    /// <exception cref="IOException">The hook couldn't be changed, e.g. because it's been deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">The hook couldn't be changed.</exception>
    GitHook MakeExecutable(string folder, string name);

    /// <summary>
    /// Deletes a hook. Deleting one that doesn't exist does nothing.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="name"/> isn't a hook git runs.</exception>
    /// <exception cref="IOException">The hook couldn't be deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">The hook couldn't be deleted.</exception>
    void Delete(string folder, string name);
}
