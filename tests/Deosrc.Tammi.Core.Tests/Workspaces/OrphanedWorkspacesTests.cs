using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Tests.Git;
using Deosrc.Tammi.Core.Tests.Settings;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.Core.Tests.Workspaces;

public sealed class OrphanedWorkspacesTests : IDisposable
{
    private readonly TempRepositories _repos = new();
    private readonly GitWorktreeService _worktrees;
    private readonly WorkspaceStore _store;
    private readonly InMemorySettingsStore _settings;
    private readonly FoldersInUse _inUse = new();
    private readonly OrphanedWorkspaces _orphans;

    public OrphanedWorkspacesTests()
    {
        var reader = new GitRepositoryReader();
        _worktrees = new GitWorktreeService(_repos.Git, reader);
        _store = new WorkspaceStore(_repos.PathTo("data"), [], []);
        _settings = new InMemorySettingsStore(new AppSettings
        {
            General = new GeneralSettings { DefaultWorkspaceParentFolder = Parent },
        });
        _orphans = new OrphanedWorkspaces(_store, _settings, new Paths(_repos.PathTo("data")), _worktrees, reader, _inUse);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Parent => _repos.PathTo("workspaces");

    public void Dispose() => _repos.Dispose();

    [Fact]
    public async Task NoWorkspacesFolder_FindsNothing()
    {
        Assert.Empty(await _orphans.FindAsync(Token));
    }

    [Fact]
    public async Task FindsOnlyFoldersTammiDoesNotKnow()
    {
        string orphan = Folder("orphan");
        Folder(".hidden");
        TempRepositories.WriteFile(Parent, "file.txt", "not a folder");
        await _store.SaveAsync(
            new Workspace { Id = Workspace.NewId(), Name = "Known", Folder = Folder("known") }, Token);
        await _store.SaveAsync(
            new Workspace { Id = Workspace.NewId(), Name = "Nested", Folder = Folder("group/nested") }, Token);
        string local = Folder("local");
        string monitored = Folder("monitored");
        await _settings.UpdateAsync(
            settings => settings with
            {
                Git = settings.Git with { LocalRepositories = [local], MonitoredFolders = [monitored] },
            },
            Token);
        using var claim = _inUse.Claim(Folder("being-created"));

        Assert.Equal([orphan], await _orphans.FindAsync(Token));
    }

    [Fact]
    public async Task RepositoriesFoundInAMonitoredFolder_AreNotOrphans()
    {
        Folder("clone/.git");
        string orphan = Folder("orphan");
        await _settings.UpdateAsync(
            settings => settings with { Git = settings.Git with { MonitoredFolders = [Parent] } }, Token);

        // The workspaces folder is itself monitored, so only the repository the scan finds is left out.
        Assert.Equal([orphan], await _orphans.FindAsync(Token));

        await _settings.UpdateAsync(
            settings => settings with { Git = settings.Git with { MonitoredFolders = [_repos.PathTo(".")] } }, Token);

        // As it is when a folder holding the workspaces folder is monitored.
        Assert.Equal([orphan], await _orphans.FindAsync(Token));
    }

    [Fact]
    public async Task UnreadableIndex_FindsNothing()
    {
        Folder("orphan");
        TempRepositories.WriteFile(_repos.PathTo("data"), WorkspaceStore.IndexFileName, "not json");

        Assert.Empty(await _orphans.FindAsync(Token));
    }

    [Fact]
    public async Task DeletesTheSelectedFolderOnly()
    {
        string orphan = Folder("orphan");
        TempRepositories.WriteFile(orphan, "notes.txt", "notes");
        string other = Folder("other");

        var plan = Assert.Single(await _orphans.PlanAsync([orphan], Token));
        Assert.False(plan.CouldLoseWork);
        var result = Assert.Single(await _orphans.DeleteAsync([plan], Token));

        Assert.True(result.Succeeded, result.Error);
        Assert.False(Directory.Exists(orphan));
        Assert.True(Directory.Exists(other));
    }

    [Fact]
    public async Task ClonedRepository_IsReportedAsWorkToLose()
    {
        Folder("orphan/api/.git");

        var plan = Assert.Single(await _orphans.PlanAsync([Path.Combine(Parent, "orphan")], Token));

        Assert.Equal(Path.Combine(Parent, "orphan", "api"), Assert.Single(plan.Clones));
        Assert.True(plan.CouldLoseWork);
    }

    [Fact]
    public async Task Worktree_IsRemovedFromItsRepositoryKeepingItsBranch()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        string clone = await _repos.CloneAsync(remote, "clone");
        string orphan = Folder("orphan");
        string worktree = Path.Combine(orphan, "api");
        await _worktrees.CreateWorktreeAsync(
            new CreateWorktreeRequest { RepositoryPath = clone, WorktreePath = worktree, BranchName = "fix" }, Token);
        TempRepositories.WriteFile(worktree, "new.txt", "new");

        var plan = Assert.Single(await _orphans.PlanAsync([orphan], Token));
        Assert.True(Assert.Single(plan.Worktrees).NeedsConfirmation);
        var result = Assert.Single(await _orphans.DeleteAsync([plan], Token));

        Assert.True(result.Succeeded, result.Error);
        Assert.False(Directory.Exists(orphan));
        var listed = await _repos.RunAsync(clone, "worktree", "list", "--porcelain");
        Assert.DoesNotContain(listed.OutputLines, line => line.Contains("orphan", StringComparison.Ordinal));
        var branches = await _repos.RunAsync(clone, "branch", "--list", "fix");
        Assert.NotEmpty(branches.OutputLines);
    }

    [Fact]
    public async Task SomethingAddedSinceItWasChecked_StopsDeleting()
    {
        string orphan = Folder("orphan");
        var plans = await _orphans.PlanAsync([orphan], Token);
        TempRepositories.WriteFile(orphan, "new.txt", "new");

        var result = Assert.Single(await _orphans.DeleteAsync(plans, Token));

        Assert.False(result.Succeeded);
        Assert.True(Directory.Exists(orphan));
    }

    [Fact]
    public async Task FolderAddedToTammiSinceItWasChecked_IsKept()
    {
        string orphan = Folder("orphan");
        var plans = await _orphans.PlanAsync([orphan], Token);
        await _store.SaveAsync(new Workspace { Id = Workspace.NewId(), Name = "Known", Folder = orphan }, Token);

        var result = Assert.Single(await _orphans.DeleteAsync(plans, Token));

        Assert.False(result.Succeeded);
        Assert.True(Directory.Exists(orphan));
    }

    private string Folder(string path) => Directory.CreateDirectory(Path.Combine(Parent, path)).FullName;

    private sealed class Paths(string dataDirectory) : IAppPaths
    {
        public string ConfigDirectory => dataDirectory;

        public string DataDirectory => dataDirectory;

        public string CacheDirectory => dataDirectory;

        public string LogDirectory => dataDirectory;
    }
}
