namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Reads a file's diff with <see cref="IGitRepositoryReader"/>, or with the git CLI when whitespace is ignored.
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

        FileDiff real = reader.ReadDiff(path, source, file, oldPath, sha, options.ContextLines);
        if (!options.NeedsCli || real.IsBinary || real.Hunks.Count == 0 || IsOnlyAdditions(real))
        {
            // Nothing to ignore: a new file is all additions, whatever the whitespace.
            return real;
        }

        string[] paths = oldPath is null ? [file] : [file, oldPath];
        string[] arguments = source switch
        {
            GitDiffSource.Commit =>
                ["show", "--format=", "--first-parent", "-m", "--no-color", "--no-ext-diff", "-M", .. options.ToArguments(), sha ?? "", "--", .. paths],
            GitDiffSource.Staged =>
                ["diff", "--cached", "--no-color", "--no-ext-diff", "-M", .. options.ToArguments(), "--", .. paths],
            _ => ["diff", "--no-color", "--no-ext-diff", .. options.ToArguments(), "--", .. paths],
        };

        GitCommandResult result = await git.RunAsync(path, arguments, cancellationToken: cancellationToken).ConfigureAwait(false);
        (IReadOnlyList<DiffHunk> hunks, bool truncated) = FileDiffParser.Parse(result.StandardOutput);
        return new FileDiff(real.Path, real.OldPath, hunks, IsTruncated: truncated);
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

    private static bool IsOnlyAdditions(FileDiff diff) =>
        diff.Hunks.All(hunk => hunk.Lines.All(line => line.Kind is DiffLineKind.Added or DiffLineKind.Note));
}
