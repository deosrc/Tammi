using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Tests.Git;

public sealed class GitHooksTests : IDisposable
{
    private readonly TempRepositories _repos = new();
    private readonly GitHooks _hooks;

    public GitHooksTests() => _hooks = new GitHooks(_repos.Git);

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose() => _repos.Dispose();

    private async Task<string> CreateRepositoryAsync()
    {
        var remote = await _repos.CreateRemoteAsync("origin");
        return await _repos.CloneAsync(remote, "repo");
    }

    [Fact]
    public async Task GetFolderAsync_ByDefault_IsTheRepositorysOwnHooksFolder()
    {
        var repository = await CreateRepositoryAsync();

        var folder = await _hooks.GetFolderAsync(repository, CancellationToken);

        Assert.Equal(Path.Combine(repository, ".git", "hooks"), folder.Path);
        Assert.Null(folder.ConfiguredPath);
        Assert.False(folder.IsConfigured);
    }

    [Fact]
    public async Task GetFolderAsync_FromALinkedWorktree_IsTheRepositorysHooksFolder()
    {
        var repository = await CreateRepositoryAsync();
        var worktree = _repos.PathTo("worktree");
        await _repos.RunAsync(repository, "worktree", "add", "-b", "feature", worktree);

        var folder = await _hooks.GetFolderAsync(worktree, CancellationToken);

        Assert.Equal(Path.Combine(repository, ".git", "hooks"), folder.Path);
    }

    [Fact]
    public async Task GetFolderAsync_WithCoreHooksPath_IsThatFolder()
    {
        var repository = await CreateRepositoryAsync();
        await _repos.RunAsync(repository, "config", "core.hooksPath", ".githooks");

        var folder = await _hooks.GetFolderAsync(repository, CancellationToken);

        Assert.Equal(Path.Combine(repository, ".githooks"), folder.Path);
        Assert.Equal(".githooks", folder.ConfiguredPath);
    }

    [Fact]
    public async Task List_LeavesOutSamplesAndOtherFiles()
    {
        var repository = await CreateRepositoryAsync();
        var folder = (await _hooks.GetFolderAsync(repository, CancellationToken)).Path;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "pre-commit.sample"), "#!/bin/sh\n");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "");
        _hooks.Write(folder, "pre-push", "#!/bin/sh\n");
        _hooks.Write(folder, "commit-msg", "#!/bin/sh\n");

        var hooks = _hooks.List(folder);

        Assert.Equal(["commit-msg", "pre-push"], hooks.Select(hook => hook.Name));
    }

    [Fact]
    public void List_MissingFolder_IsEmpty()
    {
        Assert.Empty(_hooks.List(_repos.PathTo("missing")));
    }

    [Fact]
    public void Write_CreatesTheFolder_WithLineFeeds_AndMakesItExecutable()
    {
        var folder = _repos.PathTo("hooks");

        var hook = _hooks.Write(folder, "pre-commit", "#!/bin/sh\r\necho hi\r\n");

        Assert.Equal(Path.Combine(folder, "pre-commit"), hook.Path);
        Assert.True(hook.IsExecutable);
        Assert.Equal("#!/bin/sh\necho hi\n", File.ReadAllText(hook.Path));
        Assert.Equal("#!/bin/sh\necho hi\n", _hooks.Read(folder, "pre-commit"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(File.GetUnixFileMode(hook.Path).HasFlag(UnixFileMode.UserExecute));
        }
    }

    [Fact]
    public void MakeExecutable_AddsExecuteWhereItCanBeRead()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Git runs every hook on Windows.");
            return;
        }

        var folder = _repos.PathTo("hooks");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "post-merge");
        File.WriteAllText(path, "#!/bin/sh\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        Assert.False(Assert.Single(_hooks.List(folder)).IsExecutable);

        var hook = _hooks.MakeExecutable(folder, "post-merge");

        Assert.True(hook.IsExecutable);
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute,
            File.GetUnixFileMode(path));
    }

    [Fact]
    public void Delete_RemovesTheHook_AndDoesNothingWhenItsMissing()
    {
        var folder = _repos.PathTo("hooks");
        _hooks.Write(folder, "pre-commit", "#!/bin/sh\n");

        _hooks.Delete(folder, "pre-commit");
        _hooks.Delete(folder, "pre-commit");

        Assert.Empty(_hooks.List(folder));
    }

    [Theory]
    [InlineData("../config")]
    [InlineData("pre-commit.sample")]
    [InlineData("not-a-hook")]
    public void UnknownName_Throws(string name)
    {
        var folder = _repos.PathTo("hooks");

        Assert.Throws<ArgumentException>(() => _hooks.Write(folder, name, "#!/bin/sh\n"));
        Assert.Throws<ArgumentException>(() => _hooks.Read(folder, name));
        Assert.Throws<ArgumentException>(() => _hooks.Delete(folder, name));
        Assert.False(File.Exists(Path.Combine(folder, name)));
    }

    [Fact]
    public void NewScript_IsAShellScript_ForEveryHook()
    {
        Assert.All(GitHookKinds.All, kind => Assert.StartsWith("#!/bin/sh\n", GitHooks.NewScript(kind.Name).ReplaceLineEndings("\n")));
    }

    [Fact]
    public async Task PostCheckout_RunsWhenAWorktreeIsAdded()
    {
        var repository = await CreateRepositoryAsync();
        var folder = await _hooks.GetFolderAsync(repository, CancellationToken);
        var script = GitHooks.NewScript(GitHookKinds.PostCheckout).ReplaceLineEndings("\n").Replace(
            "    :\n",
            "    echo set up > setup.txt\n",
            StringComparison.Ordinal);
        Assert.Contains("setup.txt", script, StringComparison.Ordinal);
        _hooks.Write(folder.Path, GitHookKinds.PostCheckout, script);

        var worktree = _repos.PathTo("worktree");
        await _repos.RunAsync(repository, "worktree", "add", "-b", "feature", worktree);
        await _repos.RunAsync(worktree, "checkout", "-b", "another");

        Assert.Equal("set up\n", File.ReadAllText(Path.Combine(worktree, "setup.txt")).ReplaceLineEndings("\n"));
        File.Delete(Path.Combine(worktree, "setup.txt"));
        await _repos.RunAsync(worktree, "checkout", "feature");
        Assert.False(File.Exists(Path.Combine(worktree, "setup.txt")));
    }

    [Fact]
    public void Kinds_AreInAlphabeticalOrder_WithoutDuplicates()
    {
        var names = GitHookKinds.All.Select(kind => kind.Name).ToList();

        Assert.Equal(names.Order(StringComparer.Ordinal), names);
        Assert.Equal(names.Count, names.Distinct().Count());
    }
}
