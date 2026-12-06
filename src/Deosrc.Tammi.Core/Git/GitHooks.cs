using System.Text;

namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Reads and changes a repository's local hooks. The git CLI finds the hooks folder, so <c>core.hooksPath</c> and
/// worktrees are handled as git handles them, and the hooks are read and written as files.
/// </summary>
/// <param name="git">Runs git.</param>
public sealed class GitHooks(IGitCli git) : IGitHooks
{
    private const string HooksPathKey = "core.hooksPath";

    // git config exits with 1 when --get finds no value.
    private const int NotFoundExitCode = 1;

    private const UnixFileMode AnyExecute =
        UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// The script a new hook starts with: a shell script that does nothing, with a note on what git passes it. A new
    /// <c>post-checkout</c> hook starts with a place to set up a new worktree.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="name"/> isn't a hook git runs.</exception>
    public static string NewScript(string name)
    {
        var kind = KindOf(name);
        if (kind.Name == GitHookKinds.PostCheckout)
        {
            return """
                #!/bin/sh
                # Runs after a checkout or switch, a clone, and when a worktree is added, in the working tree.
                # $1 is the previous HEAD, $2 the new HEAD, and $3 is 1 for a branch checkout or 0 for a file checkout.
                # If it fails, the command that ran it fails too, including adding a worktree.

                # A new worktree (or clone) has no previous HEAD, so $1 is all zeros.
                if [ -z "$(printf '%s' "$1" | tr -d 0)" ]; then
                    # Set up the new worktree here, e.g. copy a file that isn't committed from the main worktree:
                    # cp "$(git rev-parse --path-format=absolute --git-common-dir)/../.env" .env
                    :
                fi

                """;
        }

        return $"""
            #!/bin/sh
            # {kind.Description}. See `git help hooks` for its arguments.


            """;
    }

    /// <inheritdoc />
    public async Task<GitHooksFolder> GetFolderAsync(string repositoryPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryPath);

        // Relative to the working directory, unless git gives a full path. This takes core.hooksPath into account, and
        // for a linked worktree gives the hooks folder it shares with the repository.
        var folder = await git.RunAsync(repositoryPath, ["rev-parse", "--git-path", "hooks"], cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var path = Path.GetFullPath(Path.Combine(repositoryPath, folder.StandardOutput.TrimEnd('\r', '\n')));

        var configured = await git.RunAsync(
                repositoryPath,
                ["config", "--get", HooksPathKey],
                new GitCommandOptions { ThrowOnError = false },
                cancellationToken)
            .ConfigureAwait(false);
        if (!configured.Succeeded && configured.ExitCode != NotFoundExitCode)
        {
            throw new GitCommandException(configured);
        }

        var value = configured.Succeeded ? configured.StandardOutput.TrimEnd('\r', '\n') : "";
        return new GitHooksFolder(Path.TrimEndingDirectorySeparator(path), value.Length == 0 ? null : value);
    }

    /// <inheritdoc />
    public IReadOnlyList<GitHook> List(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return
        [
            .. GitHookKinds.All
                .Select(kind => Path.Combine(folder, kind.Name))
                .Where(File.Exists)
                .Select(path => ToHook(KindOf(Path.GetFileName(path)), path)),
        ];
    }

    /// <inheritdoc />
    public string Read(string folder, string name) => File.ReadAllText(PathOf(folder, name));

    /// <inheritdoc />
    public GitHook Write(string folder, string name, string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        var path = PathOf(folder, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, script.ReplaceLineEndings("\n"), Utf8WithoutBom);
        return MakeExecutable(folder, name);
    }

    /// <inheritdoc />
    public GitHook MakeExecutable(string folder, string name)
    {
        var path = PathOf(folder, name);
        if (!OperatingSystem.IsWindows())
        {
            // Like chmod +x: executable by whoever can read it.
            var mode = File.GetUnixFileMode(path);
            var execute = UnixFileMode.UserExecute;
            if (mode.HasFlag(UnixFileMode.GroupRead))
            {
                execute |= UnixFileMode.GroupExecute;
            }

            if (mode.HasFlag(UnixFileMode.OtherRead))
            {
                execute |= UnixFileMode.OtherExecute;
            }

            if ((mode & execute) != execute)
            {
                File.SetUnixFileMode(path, mode | execute);
            }
        }

        return ToHook(KindOf(name), path);
    }

    /// <inheritdoc />
    public void Delete(string folder, string name) => File.Delete(PathOf(folder, name));

    // Only a hook's own name is accepted, so nothing outside the hooks folder can be read or written.
    private static string PathOf(string folder, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return Path.Combine(folder, KindOf(name).Name);
    }

    private static GitHookKind KindOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return GitHookKinds.Find(name)
            ?? throw new ArgumentException($"Git has no hook named \"{name}\".", nameof(name));
    }

    private static GitHook ToHook(GitHookKind kind, string path) =>
        new(kind, path, OperatingSystem.IsWindows() || (File.GetUnixFileMode(path) & AnyExecute) != 0);
}
