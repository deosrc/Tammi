namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Fetches, pulls and pushes with the <c>git</c> CLI.
/// </summary>
public sealed class GitSync(IGitCli git) : IGitSync
{
    // The lease alone passes once the remote's new commits have been fetched, as happens in the background, so also
    // require them to have been in the local branch.
    private static readonly string[] s_forceArguments = ["--force-with-lease", "--force-if-includes"];

    /// <inheritdoc />
    public Task FetchAsync(string path, IProgress<string>? progress = null, CancellationToken cancellationToken = default) =>
        RunAsync(GitSyncOperation.Fetch, path, ["fetch", "--all", "--prune", "--recurse-submodules=yes", "--progress"], progress, cancellationToken);

    /// <inheritdoc />
    public async Task PullAsync(string path, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        await RequireBranchAsync(GitSyncOperation.Pull, path, cancellationToken).ConfigureAwait(false);

        List<string> arguments = ["pull", "--progress", "--no-edit"];

        // Git refuses to pull diverged branches unless it's told how to combine them. Merging is git's classic
        // behaviour, so it's what an unconfigured pull does here, and the conflicts show in the working changes.
        if (!await HasConfigAsync(path, "pull.rebase", cancellationToken).ConfigureAwait(false)
            && !await HasConfigAsync(path, "pull.ff", cancellationToken).ConfigureAwait(false))
        {
            arguments.Add("--no-rebase");
        }

        await RunAsync(GitSyncOperation.Pull, path, arguments, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task PushAsync(string path, IProgress<string>? progress = null, CancellationToken cancellationToken = default, bool force = false)
    {
        await RequireBranchAsync(GitSyncOperation.Push, path, cancellationToken).ConfigureAwait(false);

        GitCommandResult upstream = await git.RunAsync(
            path,
            ["rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{upstream}"],
            new GitCommandOptions { ThrowOnError = false },
            cancellationToken).ConfigureAwait(false);

        List<string> target = [];
        if (!upstream.Succeeded)
        {
            string remote = await ChooseRemoteAsync(path, cancellationToken).ConfigureAwait(false);
            target.AddRange(["--set-upstream", remote, "HEAD"]);
        }

        List<string> arguments = ["push", "--progress", .. force ? s_forceArguments : [], .. target];
        try
        {
            await RunAsync(GitSyncOperation.Push, path, arguments, progress, cancellationToken).ConfigureAwait(false);
        }
        catch (GitSyncException ex) when (ex.Failure == GitSyncFailure.ForcePushRequired)
        {
            // Git says "non-fast-forward" both after a rebase and when the remote has someone else's commits that have
            // been fetched. Only offer a force push that would be accepted.
            if (await CanForcePushAsync(path, target, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }

            throw new GitSyncException(
                GitSyncOperation.Push,
                GitSyncFailure.PushRejected,
                GitSyncErrors.PushRejectedMessage,
                ex.Details,
                ex);
        }
    }

    /// <summary>
    /// Tries the force push without changing anything. The pre-push hook is skipped, as nothing is pushed.
    /// </summary>
    private async Task<bool> CanForcePushAsync(string path, IReadOnlyList<string> target, CancellationToken cancellationToken)
    {
        GitCommandResult result = await git.RunAsync(
            path,
            ["push", "--dry-run", "--no-verify", .. s_forceArguments, .. target],
            new GitCommandOptions { ThrowOnError = false },
            cancellationToken).ConfigureAwait(false);
        return result.Succeeded;
    }

    private async Task RunAsync(
        GitSyncOperation operation,
        string path,
        IReadOnlyList<string> arguments,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        GitCommandResult result = await git.RunAsync(
            path,
            arguments,
            new GitCommandOptions
            {
                ThrowOnError = false,
                OnErrorLine = progress is null ? null : line => progress.Report(line.Trim()),
            },
            cancellationToken).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            throw GitSyncErrors.Classify(operation, result);
        }
    }

    /// <summary>
    /// Pulling and pushing need a branch. A submodule is usually on a detached HEAD, so say so rather than showing
    /// git's advice about setting up tracking.
    /// </summary>
    private async Task RequireBranchAsync(GitSyncOperation operation, string path, CancellationToken cancellationToken)
    {
        GitCommandResult branch = await git.RunAsync(
            path,
            ["symbolic-ref", "--quiet", "HEAD"],
            new GitCommandOptions { ThrowOnError = false },
            cancellationToken).ConfigureAwait(false);
        if (!branch.Succeeded)
        {
            throw new GitSyncException(
                operation,
                GitSyncFailure.DetachedHead,
                $"No branch is checked out, so there's nothing to {operation.ToString().ToLowerInvariant()}. Check out a branch first.",
                "");
        }
    }

    private async Task<string> ChooseRemoteAsync(string path, CancellationToken cancellationToken)
    {
        GitCommandResult result = await git.RunAsync(path, ["remote"], cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        IReadOnlyList<string> remotes = result.OutputLines;
        if (remotes.Count == 0)
        {
            throw new GitSyncException(
                GitSyncOperation.Push,
                GitSyncFailure.NoRemote,
                "This repository has no remote to push to.",
                "");
        }

        return remotes.Contains("origin") ? "origin" : remotes[0];
    }

    private async Task<bool> HasConfigAsync(string path, string key, CancellationToken cancellationToken)
    {
        GitCommandResult result = await git.RunAsync(
            path,
            ["config", "--get", key],
            new GitCommandOptions { ThrowOnError = false },
            cancellationToken).ConfigureAwait(false);
        return result.Succeeded;
    }
}
