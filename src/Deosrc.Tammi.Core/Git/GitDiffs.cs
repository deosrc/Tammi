namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Reads a file's diff with <see cref="IGitRepositoryReader"/>, or with the git CLI for a side of a conflict.
/// </summary>
public sealed class GitDiffs(IGitRepositoryReader reader, IGitCli git) : IGitDiffs
{
    /// <inheritdoc />
    public async Task<FileDiff> ReadAsync(
        string path,
        GitDiffSource source,
        string file,
        GitDiffOptions options,
        string? oldPath = null,
        string? sha = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (source is GitDiffSource.ConflictOurs or GitDiffSource.ConflictTheirs)
        {
            return await ReadConflictSideAsync(path, source, file, options, cancellationToken).ConfigureAwait(false);
        }

        return reader.ReadDiff(path, source, file, oldPath, sha, options.ContextLines);
    }

    /// <summary>
    /// Compares the index's versions of a conflicted file: stage 1 is the common ancestor, 2 is ours and 3 is theirs.
    /// A side that doesn't have the file (it was added or deleted) compares as empty.
    /// </summary>
    private async Task<FileDiff> ReadConflictSideAsync(
        string path, GitDiffSource source, string file, GitDiffOptions options, CancellationToken cancellationToken)
    {
        // A side without the file compares as an empty blob, which has to be stored for git diff to find it.
        async Task<string> EmptyBlobAsync() =>
            (await git.RunAsync(
                path,
                ["hash-object", "-w", "--stdin"],
                new GitCommandOptions { StandardInput = "" },
                cancellationToken).ConfigureAwait(false)).StandardOutput.Trim();

        async Task<string> StageAsync(int stage)
        {
            GitCommandResult result = await git.RunAsync(
                path,
                ["rev-parse", "--verify", "--quiet", $":{stage}:{file}"],
                new GitCommandOptions { ThrowOnError = false },
                cancellationToken).ConfigureAwait(false);
            return result.Succeeded ? result.StandardOutput.Trim() : await EmptyBlobAsync().ConfigureAwait(false);
        }

        string baseBlob = await StageAsync(1).ConfigureAwait(false);
        string sideBlob = await StageAsync(source == GitDiffSource.ConflictOurs ? 2 : 3).ConfigureAwait(false);
        if (baseBlob == sideBlob)
        {
            return FileDiff.Empty(file);
        }

        GitCommandResult diff = await git.RunAsync(
            path,
            ["diff", "--no-color", "--no-ext-diff", .. options.ToArguments(), baseBlob, sideBlob],
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (diff.StandardOutput.Contains("Binary files", StringComparison.Ordinal))
        {
            return new FileDiff(file, null, [], IsBinary: true);
        }

        (IReadOnlyList<DiffHunk> hunks, bool truncated) = FileDiffParser.Parse(diff.StandardOutput);
        return new FileDiff(file, null, hunks, IsTruncated: truncated);
    }
}
