namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Stages, unstages and commits with the <c>git</c> CLI.
/// </summary>
public sealed class GitWorkingTree(IGitCli git) : IGitWorkingTree
{
    private const string MessageFileName = "COMMIT_EDITMSG";

    /// <inheritdoc />
    public async Task StageAsync(string path, IReadOnlyCollection<string> files, CancellationToken cancellationToken = default)
    {
        if (files.Count == 0)
        {
            return;
        }

        await git.RunAsync(path, ["add", "-A", "--", .. files], cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UnstageAsync(string path, IReadOnlyCollection<string> files, CancellationToken cancellationToken = default)
    {
        if (files.Count == 0)
        {
            return;
        }

        // Before the first commit there's no HEAD to restore from, so the files come out of the index instead.
        GitCommandResult head = await git.RunAsync(
            path,
            ["rev-parse", "--verify", "--quiet", "HEAD"],
            new GitCommandOptions { ThrowOnError = false },
            cancellationToken).ConfigureAwait(false);
        string[] arguments = head.ExitCode == 0
            ? ["restore", "--staged", "--", .. files]
            : ["rm", "--cached", "-r", "--quiet", "--ignore-unmatch", "--", .. files];
        await git.RunAsync(path, arguments, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DiscardAsync(
        string path,
        IReadOnlyCollection<string> tracked,
        IReadOnlyCollection<string> untracked,
        CancellationToken cancellationToken = default)
    {
        if (tracked.Count > 0)
        {
            await git.RunAsync(path, ["restore", "--", .. tracked], cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        if (untracked.Count > 0)
        {
            await git.RunAsync(path, ["clean", "-f", "-d", "--quiet", "--", .. untracked], cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task DiscardAllAsync(string path, CancellationToken cancellationToken = default)
    {
        await git.RunAsync(path, ["restore", "--", "."], cancellationToken: cancellationToken).ConfigureAwait(false);
        await git.RunAsync(path, ["clean", "-f", "-d", "--quiet"], cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task ResetAsync(string path, string target, GitResetMode mode, CancellationToken cancellationToken = default)
    {
        string option = mode switch
        {
            GitResetMode.Soft => "--soft",
            GitResetMode.Hard => "--hard",
            _ => "--mixed",
        };
        await git.RunAsync(path, ["reset", option, "--quiet", target, "--"], cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task CommitAsync(string path, string message, CancellationToken cancellationToken = default)
    {
        await git.RunAsync(
            path,
            ["commit", "--cleanup=strip", "-F", "-"],
            new GitCommandOptions { StandardInput = message },
            cancellationToken).ConfigureAwait(false);
        await WriteMessageAsync(path, "", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<string> ReadMessageAsync(string path, CancellationToken cancellationToken = default)
    {
        string file = await MessageFileAsync(path, cancellationToken).ConfigureAwait(false);
        return File.Exists(file)
            ? (await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false)).TrimEnd('\r', '\n')
            : "";
    }

    /// <inheritdoc />
    public async Task WriteMessageAsync(string path, string message, CancellationToken cancellationToken = default)
    {
        string file = await MessageFileAsync(path, cancellationToken).ConfigureAwait(false);
        if (message.Length == 0)
        {
            File.Delete(file);
            return;
        }

        await File.WriteAllTextAsync(file, message, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<GitInProgressOperation> GetInProgressOperationAsync(string path, CancellationToken cancellationToken = default)
    {
        string gitDir = await GitDirectoryAsync(path, cancellationToken).ConfigureAwait(false);
        if (File.Exists(Path.Combine(gitDir, "MERGE_HEAD")))
        {
            return GitInProgressOperation.Merge;
        }

        if (Directory.Exists(Path.Combine(gitDir, "rebase-merge")) || Directory.Exists(Path.Combine(gitDir, "rebase-apply")))
        {
            return GitInProgressOperation.Rebase;
        }

        if (File.Exists(Path.Combine(gitDir, "CHERRY_PICK_HEAD")))
        {
            return GitInProgressOperation.CherryPick;
        }

        return File.Exists(Path.Combine(gitDir, "REVERT_HEAD")) ? GitInProgressOperation.Revert : GitInProgressOperation.None;
    }

    /// <inheritdoc />
    public async Task AbortInProgressOperationAsync(string path, CancellationToken cancellationToken = default)
    {
        string command = await GetInProgressOperationAsync(path, cancellationToken).ConfigureAwait(false) switch
        {
            GitInProgressOperation.Merge => "merge",
            GitInProgressOperation.Rebase => "rebase",
            GitInProgressOperation.CherryPick => "cherry-pick",
            GitInProgressOperation.Revert => "revert",
            _ => throw new GitException("There's no merge, rebase, cherry-pick or revert in progress to abort."),
        };
        await git.RunAsync(path, [command, "--abort"], cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task ResolveConflictAsync(string path, string file, GitConflictSide side, CancellationToken cancellationToken = default)
    {
        string option = side == GitConflictSide.Ours ? "--ours" : "--theirs";
        GitCommandResult checkout = await git.RunAsync(
            path,
            ["checkout", option, "--", file],
            new GitCommandOptions { ThrowOnError = false },
            cancellationToken).ConfigureAwait(false);
        if (checkout.Succeeded)
        {
            await git.RunAsync(path, ["add", "--", file], cancellationToken: cancellationToken).ConfigureAwait(false);
            return;
        }

        // The chosen side deleted the file, so there's no version of it to check out. Keeping that side means deleting it.
        await git.RunAsync(path, ["rm", "--quiet", "--", file], cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ReadConflictBaseLinesAsync(string path, string file, CancellationToken cancellationToken = default)
    {
        GitCommandResult result = await git.RunAsync(
            path,
            ["show", $":1:{file}"],
            new GitCommandOptions { ThrowOnError = false },
            cancellationToken).ConfigureAwait(false);
        return result.Succeeded ? SplitLines(result.StandardOutput) : [];
    }

    /// <inheritdoc />
    public async Task ResolveConflictAsync(string path, string file, IReadOnlyList<string> lines, CancellationToken cancellationToken = default)
    {
        string fullPath = Path.Combine(path, file);
        string current = File.Exists(fullPath) ? await File.ReadAllTextAsync(fullPath, cancellationToken).ConfigureAwait(false) : "";
        string eol = current.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        bool finalNewline = current.Length == 0 || current.EndsWith('\n');
        string text = string.Join(eol, lines) + (finalNewline && lines.Count > 0 ? eol : "");
        await File.WriteAllTextAsync(fullPath, text, cancellationToken).ConfigureAwait(false);
        await git.RunAsync(path, ["add", "--", file], cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static List<string> SplitLines(string text)
    {
        List<string> lines = [.. text.Split('\n').Select(line => line.TrimEnd('\r'))];
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    /// <summary>
    /// The git directory differs for a worktree or submodule, where the repository's .git is a file pointing elsewhere.
    /// </summary>
    private async Task<string> MessageFileAsync(string path, CancellationToken cancellationToken) =>
        Path.Combine(await GitDirectoryAsync(path, cancellationToken).ConfigureAwait(false), MessageFileName);

    private async Task<string> GitDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        GitCommandResult result = await git.RunAsync(
            path,
            ["rev-parse", "--absolute-git-dir"],
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return result.StandardOutput.Trim();
    }
}
