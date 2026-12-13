using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;
using Deosrc.Tammi.Core.Tests.Git;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.Core.Tests.Workspaces;

/// <summary>
/// Remote-only Repositories cloned into the Workspace Folder, by <see cref="WorkspaceCreator"/> and
/// <see cref="WorkspaceEditor"/>, and deleted with it by <see cref="WorkspaceDeleter"/>.
/// </summary>
public sealed class WorkspaceClonesTests : IDisposable
{
    private const string Branch = "ABC-1-fix-login";

    private readonly TempRepositories _repos = new();
    private readonly GitRepositoryReader _reader = new();
    private readonly GitWorktreeService _worktrees;
    private readonly WorkspaceStore _store;
    private readonly WorkspaceCreator _creator;
    private readonly WorkspaceEditor _editor;
    private readonly WorkspaceDeleter _deleter;

    public WorkspaceClonesTests()
    {
        _worktrees = new GitWorktreeService(_repos.Git, _reader);
        _store = new WorkspaceStore(_repos.PathTo("data"), [], []);
        _creator = new WorkspaceCreator(_store, _worktrees);
        _editor = new WorkspaceEditor(_store, _worktrees);
        _deleter = new WorkspaceDeleter(_store, _worktrees, _reader);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Folder => _repos.PathTo("workspaces/Fix login");

    public void Dispose() => _repos.Dispose();

    [Fact]
    public async Task Create_Clone_ClonesIntoTheWorkspaceFolderOnTheWorkspaceBranch()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        string local = await _repos.CloneAsync(await _repos.CreateRemoteAsync("web"), "clones/web");

        var result = await _creator.CreateAsync(
            Request(Clone("api", remote), new WorkspaceCreationRepository("web", local, "origin/main", "origin")),
            cancellationToken: Token);

        string clonePath = Path.Combine(Folder, "api");
        Assert.Empty(result.Warnings);
        Assert.Equal(
            [
                new WorkspaceRepository("api", clonePath, Branch, "origin/main") { CloneUrl = remote },
                new WorkspaceRepository("web", local, Branch, "origin/main"),
            ],
            result.Workspace.Repositories);

        // A full clone, not a worktree, on a new branch that doesn't track its base.
        Assert.True(Directory.Exists(Path.Combine(clonePath, ".git")));
        Assert.Equal(WorktreeHealth.Healthy, _worktrees.CheckClone(clonePath).Health);
        var status = _reader.ReadStatus(clonePath);
        Assert.Equal(Branch, status.Branch);
        Assert.Null(status.Upstream);
        Assert.False(status.IsChanged);
        Assert.True(File.Exists(Path.Combine(clonePath, "README.md")));

        var loaded = await _store.LoadAsync(Folder, Token);
        Assert.Equal(result.Workspace.Repositories, loaded.Repositories);
    }

    [Fact]
    public async Task Create_CloneOfABranchOnTheRemote_ChecksItOutTrackingIt()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        string seed = _repos.PathTo("api-seed");
        await _repos.RunAsync(seed, "switch", "-c", "feature");
        await _repos.CommitFileAsync(seed, "feature.txt", "feature", "Feature commit");
        await _repos.RunAsync(seed, "push", "origin", "feature");

        await _creator.CreateAsync(Request(Clone("api", remote) with { BranchName = "feature" }), cancellationToken: Token);

        var status = _reader.ReadStatus(Path.Combine(Folder, "api"));
        Assert.Equal("feature", status.Branch);
        Assert.Equal("origin/feature", status.Upstream);
        Assert.True(File.Exists(Path.Combine(Folder, "api", "feature.txt")));
    }

    [Fact]
    public async Task Create_CloneFromAChosenBase_BranchesFromIt()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        string seed = _repos.PathTo("api-seed");
        await _repos.RunAsync(seed, "switch", "-c", "develop");
        await _repos.CommitFileAsync(seed, "develop.txt", "develop", "Develop commit");
        await _repos.RunAsync(seed, "push", "origin", "develop");

        await _creator.CreateAsync(
            Request(Clone("api", remote) with { MergeTarget = "origin/develop" }),
            cancellationToken: Token);

        Assert.True(File.Exists(Path.Combine(Folder, "api", "develop.txt")));
        Assert.Equal(Branch, _reader.ReadStatus(Path.Combine(Folder, "api")).Branch);
    }

    [Fact]
    public async Task Check_CloneMergeTargetIsntABranchOfTheRemote_IsAProblemAndNothingIsCreated()
    {
        string remote = await _repos.CreateRemoteAsync("api");

        var ex = await Assert.ThrowsAsync<WorkspaceCreationException>(() => _creator.CreateAsync(
            Request(Clone("api", remote) with { MergeTarget = "origin/missing" }),
            cancellationToken: Token));

        Assert.Contains(ex.Problems, problem => problem.Contains("'origin/missing' isn't a branch", StringComparison.Ordinal));
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public async Task Check_CloneRemoteCantBeRead_IsAProblem()
    {
        var problems = await _creator.CheckAsync(Request(Clone("api", _repos.PathTo("missing.git"))), Token);

        Assert.Contains(problems, problem => problem.Contains("couldn't read the branches", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Check_SameRepositoryClonedTwice_IsAProblem()
    {
        // Compared as URLs, so the SSH and HTTPS forms are the same repository.
        var problems = await _creator.CheckAsync(
            Request(Clone("api", "https://example.invalid/acme/api.git"), Clone("api-2", "git@example.invalid:acme/api")),
            Token);

        Assert.Contains(problems, problem => problem.Contains("twice", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Create_StepFailsAfterTheClone_RemovesIt()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        string app = await _repos.CloneAsync(await _repos.CreateRemoteWithSubmoduleAsync(), "clones/app");

        // The submodule can't be checked out, so the second repository fails after the clone is made.
        Directory.Move(_repos.PathTo("lib.git"), _repos.PathTo("lib.gone"));

        var ex = await Assert.ThrowsAsync<WorkspaceCreationException>(() => _creator.CreateAsync(
            Request(Clone("api", remote), new WorkspaceCreationRepository("app", app, "origin/main", "origin")),
            cancellationToken: Token));

        Assert.Empty(ex.CleanupProblems);
        Assert.False(Directory.Exists(Folder));
        Assert.Empty(await _store.ListAsync(Token));
    }

    [Fact]
    public async Task Create_CancelledAfterTheClone_RemovesIt()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        string web = await _repos.CloneAsync(await _repos.CreateRemoteAsync("web"), "clones/web");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new CancellingProgress("Fetching web", cancellation);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _creator.CreateAsync(
            Request(Clone("api", remote), new WorkspaceCreationRepository("web", web, "origin/main", "origin")),
            progress,
            cancellation.Token));

        Assert.False(Directory.Exists(Folder));
        Assert.Empty(await _store.ListAsync(Token));
    }

    [Fact]
    public async Task Load_MovedWorkspace_FindsTheCloneInItsNewFolder()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        await _creator.CreateAsync(Request(Clone("api", remote)), cancellationToken: Token);
        string moved = _repos.PathTo("moved/Fix login");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        Directory.Move(Folder, moved);

        var loaded = await _store.LoadAsync(moved, Token);

        var repository = Assert.Single(loaded.Repositories);
        Assert.True(repository.IsClone);
        Assert.Equal(remote, repository.CloneUrl);
        Assert.Equal(Path.Combine(moved, "api"), repository.LocalRepositoryPath);
    }

    [Fact]
    public async Task Edit_AddsClone_ClonesItOnTheWorkspaceBranch()
    {
        string web = await _repos.CloneAsync(await _repos.CreateRemoteAsync("web"), "clones/web");
        var workspace = (await _creator.CreateAsync(
            Request(new WorkspaceCreationRepository("web", web, "origin/main", "origin")),
            cancellationToken: Token)).Workspace;
        string remote = await _repos.CreateRemoteAsync("api");

        var result = await _editor.EditAsync(
            workspace.Id,
            new WorkspaceEditRequest { Tasks = workspace.Tasks, BranchName = Branch, AddedRepositories = [Clone("api", remote)] },
            cancellationToken: Token);

        var added = result.Workspace.Repositories[^1];
        Assert.True(added.IsClone);
        Assert.Equal(Branch, _reader.ReadStatus(Path.Combine(Folder, "api")).Branch);
        Assert.Equal(result.Workspace.Repositories, (await _store.LoadAsync(Folder, Token)).Repositories);
    }

    [Fact]
    public async Task Edit_CloneAlreadyInTheWorkspace_IsAProblem()
    {
        var created = (await _creator.CreateAsync(Request(), cancellationToken: Token)).Workspace;
        var workspace = await _store.SaveAsync(
            created with
            {
                Repositories =
                [
                    new WorkspaceRepository("api", Path.Combine(Folder, "api"), Branch, "origin/main")
                    {
                        CloneUrl = "https://example.invalid/acme/api.git",
                    },
                ],
            },
            Token);

        var problems = await _editor.CheckAsync(
            workspace.Id,
            new WorkspaceEditRequest
            {
                Tasks = workspace.Tasks,
                BranchName = Branch,
                AddedRepositories = [Clone("api-2", "git@example.invalid:acme/api.git")],
            },
            Token);

        Assert.Contains(problems, problem => problem.Contains("twice", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Edit_StepFailsAfterTheClone_RemovesItAndKeepsTheMetadata()
    {
        var workspace = (await _creator.CreateAsync(Request(), cancellationToken: Token)).Workspace;
        string remote = await _repos.CreateRemoteAsync("api");
        string app = await _repos.CloneAsync(await _repos.CreateRemoteWithSubmoduleAsync(), "clones/app");
        Directory.Move(_repos.PathTo("lib.git"), _repos.PathTo("lib.gone"));

        await Assert.ThrowsAsync<WorkspaceEditException>(() => _editor.EditAsync(
            workspace.Id,
            new WorkspaceEditRequest
            {
                Tasks = workspace.Tasks,
                BranchName = Branch,
                AddedRepositories = [Clone("api", remote), new WorkspaceCreationRepository("app", app, "origin/main", "origin")],
            },
            cancellationToken: Token));

        Assert.False(Directory.Exists(Path.Combine(Folder, "api")));
        Assert.Empty((await _store.LoadAsync(Folder, Token)).Repositories);
    }

    [Fact]
    public async Task Delete_CleanClone_DeletesItWithoutOfferingItsBranches()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        var workspace = (await _creator.CreateAsync(Request(Clone("api", remote)), cancellationToken: Token)).Workspace;

        var plan = (await _deleter.PlanAsync(workspace.Id, Token))!;

        Assert.Empty(plan.OtherContent);
        Assert.False(plan.CouldLoseWork);
        var clone = Assert.Single(plan.Worktrees);
        Assert.True(clone.IsClone);
        Assert.Equal(WorktreeHealth.Healthy, clone.Health);

        var branches = await _deleter.DeleteAsync(plan, Token);

        Assert.Empty(branches);
        Assert.False(Directory.Exists(Folder));
        Assert.Null(await _store.FindAsync(workspace.Id, Token));
    }

    [Fact]
    public async Task Delete_CloneWithUncommittedChangesAndUnpushedCommits_NeedsConfirming()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        var workspace = (await _creator.CreateAsync(Request(Clone("api", remote)), cancellationToken: Token)).Workspace;
        string clonePath = Path.Combine(Folder, "api");
        await _repos.CommitFileAsync(clonePath, "change.txt", "change", "Unpushed commit");
        TempRepositories.WriteFile(clonePath, "new.txt", "new");

        var plan = (await _deleter.PlanAsync(workspace.Id, Token))!;

        Assert.True(plan.CouldLoseWork);
        var clone = Assert.Single(plan.Worktrees);
        Assert.True(clone.NeedsConfirmation);
        Assert.Equal(1, clone.Status!.UnpushedCommitCount);

        await _deleter.DeleteAsync(plan, Token);

        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public async Task Delete_CloneChangedSinceItWasChecked_Stops()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        var workspace = (await _creator.CreateAsync(Request(Clone("api", remote)), cancellationToken: Token)).Workspace;
        var plan = (await _deleter.PlanAsync(workspace.Id, Token))!;
        TempRepositories.WriteFile(Path.Combine(Folder, "api"), "new.txt", "new");

        await Assert.ThrowsAsync<WorkspaceDeletionException>(() => _deleter.DeleteAsync(plan, Token));

        Assert.True(File.Exists(Path.Combine(Folder, "api", "new.txt")));
        Assert.NotNull(await _store.FindAsync(workspace.Id, Token));
    }

    private static WorkspaceCreationRepository Clone(string folderName, string url) =>
        new(folderName, string.Empty, "origin/main", "origin") { CloneUrl = url };

    private WorkspaceCreationRequest Request(params WorkspaceCreationRepository[] repositories) => new()
    {
        Name = "Fix login",
        Folder = Folder,
        Tasks = [new TaskReference("jira", "ABC-1")],
        BranchName = Branch,
        Repositories = repositories,
    };

    /// <summary>
    /// Cancels once a step starting with <paramref name="message"/> is reported, on the reporting thread.
    /// </summary>
    private sealed class CancellingProgress(string message, CancellationTokenSource cancellation)
        : IProgress<WorkspaceCreationProgress>
    {
        public void Report(WorkspaceCreationProgress value)
        {
            if (value.Message.StartsWith(message, StringComparison.Ordinal))
            {
                cancellation.Cancel();
            }
        }
    }
}
