namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Changes a repository's index and history with the <c>git</c> CLI: staging, unstaging, discarding, resetting and committing. Works in
/// submodules too, by giving the submodule's folder as the path.
/// </summary>
public interface IGitWorkingTree
{
    /// <summary>
    /// Stages the changes to files, including deletions.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="files">The files to stage. For a rename, include both paths.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <exception cref="GitCommandException">Git failed.</exception>
    Task StageAsync(string path, IReadOnlyCollection<string> files, CancellationToken cancellationToken = default);

    /// <summary>
    /// Unstages the changes to files, leaving the working directory as it is.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="files">The files to unstage. For a rename, include both paths.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <exception cref="GitCommandException">Git failed.</exception>
    Task UnstageAsync(string path, IReadOnlyCollection<string> files, CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards the unstaged changes to files, restoring them from the index and deleting untracked ones. Staged
    /// changes are kept. The discarded changes can't be brought back.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="tracked">The files to restore from the index. For a rename, include both paths.</param>
    /// <param name="untracked">The untracked files (or folders) to delete.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <exception cref="GitCommandException">Git failed.</exception>
    Task DiscardAsync(
        string path,
        IReadOnlyCollection<string> tracked,
        IReadOnlyCollection<string> untracked,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Discards every unstaged change in the working directory: restores tracked files from the index and deletes
    /// untracked files (but not ignored ones). Staged changes are kept. The discarded changes can't be brought back.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <exception cref="GitCommandException">Git failed.</exception>
    Task DiscardAllAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves the current branch to a commit, and resets the index and working directory as the mode says.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="target">The commit (or branch, or tag) to reset to.</param>
    /// <param name="mode">What to reset besides the branch.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <exception cref="GitCommandException">Git failed.</exception>
    Task ResetAsync(string path, string target, GitResetMode mode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits what's staged. Git's hooks run, and can reject the commit.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="message">The full commit message.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <exception cref="GitCommandException">Git failed, e.g. nothing is staged or a hook rejected the commit.</exception>
    Task CommitAsync(string path, string message, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the saved draft of the next commit's message, which git keeps in <c>COMMIT_EDITMSG</c> in the
    /// repository's git directory.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <returns>The message, or an empty string if there's none.</returns>
    Task<string> ReadMessageAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the draft of the next commit's message.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="message">The message. An empty message clears the draft.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    Task WriteMessageAsync(string path, string message, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the merge, rebase, cherry-pick or revert that has stopped and is waiting to be finished or aborted.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    Task<GitInProgressOperation> GetInProgressOperationAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Abandons the operation that's in progress (<c>merge --abort</c>, <c>rebase --abort</c> and so on), putting the
    /// branch and working directory back as they were before it started.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <exception cref="GitCommandException">Git failed, or nothing is in progress.</exception>
    Task AbortInProgressOperationAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a conflicted file by keeping one side's version of it whole, and stages the result.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="file">The conflicted file.</param>
    /// <param name="side">The version to keep.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <exception cref="GitCommandException">Git failed.</exception>
    Task ResolveConflictAsync(string path, string file, GitConflictSide side, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the lines of a conflicted file as they were in the common ancestor.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="file">The conflicted file.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <returns>The lines, or none when the sides both added the file.</returns>
    Task<IReadOnlyList<string>> ReadConflictBaseLinesAsync(string path, string file, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a conflicted file with the lines the user chose, and stages it. The file keeps its line endings, and
    /// whether it ends with one.
    /// </summary>
    /// <param name="path">The repository's (or submodule's) working directory.</param>
    /// <param name="file">The conflicted file.</param>
    /// <param name="lines">The resolved file's lines.</param>
    /// <param name="cancellationToken">Cancelling kills the git process.</param>
    /// <exception cref="GitCommandException">Git failed.</exception>
    Task ResolveConflictAsync(string path, string file, IReadOnlyList<string> lines, CancellationToken cancellationToken = default);
}
