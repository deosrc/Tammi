using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Tests.Git;
using Deosrc.Tammi.Core.Tests.Settings;
using Deosrc.Tammi.Core.Workspaces;
using Microsoft.Extensions.Time.Testing;

namespace Deosrc.Tammi.Core.Tests.Workspaces;

public sealed class WorkspaceGitGraphTests : IDisposable
{
    private readonly TempRepositories _repos = new();
    private readonly WorkspaceGitGraphs _graphs;
    private readonly FakeTimeProvider _time = new();
    private readonly InMemorySettingsStore _settings = new();

    public WorkspaceGitGraphTests() =>
        _graphs = new WorkspaceGitGraphs(new GitRepositoryReader(), new GitWorkingTree(_repos.Git), new GitSync(_repos.Git), new GitTags(_repos.Git), new GitBranches(_repos.Git), new GitStash(_repos.Git), new GitDiffs(new GitRepositoryReader(), _repos.Git), _settings, _time);

    public void Dispose()
    {
        _graphs.Dispose();
        _repos.Dispose();
    }

    [Fact]
    public async Task LoadAsync_WorkspaceBranchScope_ShowsOnlyTheWorkspaceBranchAndItsBase()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        await _repos.RunAsync(clone, "switch", "-c", "other");
        await _repos.CommitFileAsync(clone, "other.txt", "other", "On other");
        await _repos.RunAsync(clone, "switch", "main");
        await _repos.CommitFileAsync(clone, "main.txt", "main", "On main");

        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        Assert.Equal(GitGraphScope.WorkspaceBranch, graph.Scope);
        Assert.Equal(["On main", "Initial commit"], Subjects(graph));
        Assert.True(graph.IsComplete);
        Assert.Null(graph.Problem);

        await graph.SetScopeAsync(GitGraphScope.Everything);

        Assert.Contains("On other", Subjects(graph));
        Assert.Equal(2, graph.LaneCount);
    }

    [Fact]
    public async Task SearchAsync_SelectsTheNewestMatch_AndMovesBetweenMatches()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        await _repos.CommitFileAsync(clone, "a.txt", "a", "Add a thing");
        await _repos.CommitFileAsync(clone, "b.txt", "b", "Add another thing");
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        await graph.SearchAsync("thing");

        Assert.Equal(2, graph.SearchMatches.Count);
        Assert.Equal("Add another thing", graph.Selected?.Commit.Subject);
        Assert.False(graph.IsSearching);

        await graph.NextMatchAsync();
        Assert.Equal(1, graph.SearchIndex);
        Assert.Equal("Add a thing", graph.Selected?.Commit.Subject);

        await graph.NextMatchAsync();
        Assert.Equal("Add another thing", graph.Selected?.Commit.Subject);

        await graph.PreviousMatchAsync();
        Assert.Equal("Add a thing", graph.Selected?.Commit.Subject);

        graph.ClearSearch();
        Assert.Empty(graph.SearchMatches);
        Assert.Equal(-1, graph.SearchIndex);
        Assert.Equal("Add a thing", graph.Selected?.Commit.Subject);
    }

    [Fact]
    public async Task SearchAsync_MatchOnAnotherBranch_ShowsEverythingWithoutSavingTheScope()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        await _repos.RunAsync(clone, "switch", "-c", "other");
        await _repos.CommitFileAsync(clone, "other.txt", "other", "On other");
        await _repos.RunAsync(clone, "switch", "main");
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        await graph.SearchAsync("other");

        Assert.Equal(GitGraphScope.Everything, graph.Scope);
        Assert.Equal(GitGraphScope.WorkspaceBranch, _settings.Current.Git.GraphScope);
        Assert.Equal("On other", graph.Selected?.Commit.Subject);

        await graph.SetScopeAsync(GitGraphScope.WorkspaceBranch);
        Assert.Equal("", graph.SearchQuery);
        Assert.Empty(graph.SearchMatches);
    }

    [Fact]
    public async Task SearchAsync_MatchBeyondTheFirstPage_ReadsAsFarAsIt()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        for (int i = 0; i < WorkspaceGitGraph.PageSize; i++)
        {
            await _repos.RunAsync(clone, "commit", "--allow-empty", "-m", $"Filler {i}");
        }

        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();
        Assert.False(graph.IsComplete);

        await graph.SearchAsync("Initial commit");

        Assert.Equal("Initial commit", graph.Selected?.Commit.Subject);
    }

    [Fact]
    public async Task LoadAsync_LabelsCommitsWithTheirBranchesAndTags()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        await _repos.RunAsync(clone, "tag", "v1");

        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        Assert.Equal(
            ["main", "origin/main", "v1"],
            graph.LabelsFor(graph.Rows[0].Commit.Sha).Select(reference => reference.Name));
        Assert.Equal("main", graph.Refs.HeadBranch);
    }

    [Fact]
    public async Task SyncAsync_Push_UpdatesTheGraphAndLeavesNoProblem()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        await _repos.CommitFileAsync(clone, "a.txt", "a", "Add a");
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        bool worked = await graph.SyncAsync(GitSyncOperation.Push);

        Assert.True(worked);
        Assert.Null(graph.SyncProblem);
        Assert.Null(graph.Syncing);
        Assert.Equal(graph.Rows[0].Commit.Sha, graph.Refs.References.Single(r => r.Name == "origin/main").TargetSha);
    }

    [Fact]
    public async Task SyncAsync_Failure_KeepsTheProblemForTheView()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        await _repos.RunAsync(clone, "remote", "set-url", "origin", _repos.PathTo("missing.git"));
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        bool worked = await graph.SyncAsync(GitSyncOperation.Fetch);

        Assert.False(worked);
        Assert.Equal(GitSyncFailure.Network, graph.SyncProblem?.Failure);
    }

    [Fact]
    public async Task AutoFetchAsync_ShowsNewCommits_ButNotWithinTheMinimumGap()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string other = await CloneOriginAgainAsync(workspace.GetWorktreePath(repository));
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.SetScopeAsync(GitGraphScope.Everything);
        await graph.LoadAsync();

        await PushCommitAsync(other, "first.txt", "First");
        await graph.AutoFetchAsync();

        Assert.Contains("First", Subjects(graph));
        Assert.False(graph.IsAutoFetching);

        await PushCommitAsync(other, "second.txt", "Second");
        _time.Advance(WorkspaceGitGraph.MinAutoFetchGap - TimeSpan.FromSeconds(1));
        await graph.AutoFetchAsync();

        Assert.DoesNotContain("Second", Subjects(graph));

        _time.Advance(TimeSpan.FromSeconds(1));
        await graph.AutoFetchAsync();

        Assert.Contains("Second", Subjects(graph));
    }

    [Fact]
    public async Task AutoFetchAsync_SoonAfterAManualFetch_DoesNothing()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string other = await CloneOriginAgainAsync(workspace.GetWorktreePath(repository));
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();
        await graph.SyncAsync(GitSyncOperation.Fetch);

        await PushCommitAsync(other, "first.txt", "First");
        await graph.AutoFetchAsync();

        Assert.DoesNotContain("First", Subjects(graph));
    }

    [Fact]
    public async Task SyncAsync_Fetch_SoonAfterAnotherFetch_StillFetches()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string other = await CloneOriginAgainAsync(workspace.GetWorktreePath(repository));
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.SetScopeAsync(GitGraphScope.Everything);
        await graph.LoadAsync();
        await graph.AutoFetchAsync();
        await PushCommitAsync(other, "first.txt", "First");

        Assert.True(await graph.SyncAsync(GitSyncOperation.Fetch));
        Assert.Contains("First", Subjects(graph));

        await PushCommitAsync(other, "second.txt", "Second");

        Assert.True(await graph.SyncAsync(GitSyncOperation.Fetch));
        Assert.Contains("Second", Subjects(graph));
    }

    [Fact]
    public async Task AutoFetchAsync_TurnedOffInTheSettings_DoesNothingUntilTurnedOn()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string other = await CloneOriginAgainAsync(workspace.GetWorktreePath(repository));
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.SetScopeAsync(GitGraphScope.Everything);
        await graph.LoadAsync();
        await PushCommitAsync(other, "first.txt", "First");

        await _settings.UpdateAsync(
            settings => settings with { Git = settings.Git with { AutoFetch = false } },
            TestContext.Current.CancellationToken);
        await graph.AutoFetchAsync();

        Assert.DoesNotContain("First", Subjects(graph));

        await _settings.UpdateAsync(
            settings => settings with { Git = settings.Git with { AutoFetch = true } },
            TestContext.Current.CancellationToken);
        await graph.AutoFetchAsync();

        Assert.Contains("First", Subjects(graph));
    }

    [Fact]
    public async Task AutoFetchAsync_Failure_IsNotReported()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        await _repos.RunAsync(clone, "remote", "set-url", "origin", _repos.PathTo("missing.git"));
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        await graph.AutoFetchAsync();

        Assert.Null(graph.SyncProblem);
        Assert.False(graph.IsAutoFetching);
    }

    [Fact]
    public async Task KeepFetchedAsync_FetchesNowAndOnTheInterval_UntilCancelled()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string other = await CloneOriginAgainAsync(workspace.GetWorktreePath(repository));
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();
        await PushCommitAsync(other, "first.txt", "First");

        using var stop = new CancellationTokenSource();
        Task keeping = graph.KeepFetchedAsync(stop.Token);
        await WaitForAsync(() => !graph.IsAutoFetching && Subjects(graph).Contains("First"));

        await PushCommitAsync(other, "second.txt", "Second");
        _time.Advance(WorkspaceGitGraph.AutoFetchInterval);
        await WaitForAsync(() => Subjects(graph).Contains("Second"));

        await stop.CancelAsync();
        await keeping;
    }

    private async Task<string> CloneOriginAgainAsync(string clone)
    {
        GitCommandResult origin = await _repos.RunAsync(clone, "remote", "get-url", "origin");
        return await _repos.CloneAsync(origin.OutputLines[0], "other-clone");
    }

    private async Task PushCommitAsync(string clone, string file, string message)
    {
        await _repos.CommitFileAsync(clone, file, message, message);
        await _repos.RunAsync(clone, "push");
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 500 && !condition(); attempt++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task RefreshIfChangedAsync_ReadsTheGraphAgainOnlyWhenTheRefsChange()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();
        await graph.SelectAsync(graph.Rows[0].Commit.Sha);
        IReadOnlyList<GitGraphRow> before = graph.Rows;

        TempRepositories.WriteFile(clone, "uncommitted.txt", "not a commit");
        await graph.RefreshIfChangedAsync();
        Assert.Same(before, graph.Rows);

        await _repos.CommitFileAsync(clone, "a.txt", "a", "Add a");
        await graph.RefreshIfChangedAsync();

        Assert.Equal(["Add a", "Initial commit"], Subjects(graph));
        Assert.Equal("Initial commit", graph.Selected?.Commit.Subject);
    }

    [Fact]
    public async Task SelectAsync_ReadsTheCommitsChangedFiles()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        await _repos.CommitFileAsync(workspace.GetWorktreePath(repository), "a.txt", "a", "Add a");
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        await graph.SelectAsync(graph.Rows[0].Commit.Sha);

        Assert.Equal("Add a", graph.Selected?.Commit.Subject);
        Assert.Equal([new CommitFileChange("a.txt", FileChangeKind.Added)], graph.SelectedChanges);

        await graph.SelectAsync(null);

        Assert.Null(graph.Selected);
        Assert.Null(graph.SelectedChanges);
    }

    [Fact]
    public async Task LoadAsync_Submodule_ReadsTheSubmodulesHistory()
    {
        string remote = await _repos.CreateRemoteWithSubmoduleAsync();
        await _repos.CloneAsync(remote, "app", "--recurse-submodules");
        var repository = new WorkspaceRepository("app", remote, "main", "origin/main");
        Workspace workspace = WorkspaceAt(repository);

        WorkspaceGitGraph graph = _graphs.Open(workspace, repository, "lib");
        await graph.LoadAsync();

        Assert.Equal("Git: app/lib", graph.Name);
        Assert.Equal(Path.Combine(_repos.Root, "app", "lib"), graph.Path);
        Assert.Equal(["Initial commit"], Subjects(graph));
        Assert.Null(graph.Problem);
    }

    [Fact]
    public async Task LoadAsync_NoRepository_SaysWhy()
    {
        var repository = new WorkspaceRepository("missing", _repos.PathTo("missing.git"), "main", "origin/main");
        Directory.CreateDirectory(_repos.PathTo("missing"));

        WorkspaceGitGraph graph = _graphs.Open(WorkspaceAt(repository), repository);
        await graph.LoadAsync();

        Assert.NotNull(graph.Problem);
        Assert.Empty(graph.Rows);
        Assert.True(graph.IsComplete);
    }

    [Fact]
    public async Task Calls_AfterClosing_DoNothing()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        _graphs.Close(graph);

        await graph.LoadAsync();
        await graph.LoadMoreAsync();

        Assert.Empty(graph.Rows);
    }

    [Fact]
    public async Task StashAsync_SelectedFiles_ThenPopStash_MovesThemOutAndBack()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        TempRepositories.WriteFile(clone, "a.txt", "a");
        TempRepositories.WriteFile(clone, "b.txt", "b");
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        bool stashed = await graph.StashAsync([graph.UnstagedChanges.Single(change => change.Path == "a.txt")]);

        Assert.True(stashed);
        Assert.Equal("b.txt", Assert.Single(graph.UnstagedChanges).Path);
        GitStashEntry stash = Assert.Single(graph.Stashes);

        Assert.True(await graph.PopStashAsync(stash));

        Assert.Empty(graph.Stashes);
        Assert.Equal(["a.txt", "b.txt"], graph.UnstagedChanges.Select(change => change.Path));
    }

    [Fact]
    public async Task SelectStashAsync_ReadsTrackedAndNewFiles_AndOpensTheirDiffs()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        TempRepositories.WriteFile(clone, "README.md", "changed");
        TempRepositories.WriteFile(clone, "new.txt", "new");
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();
        await graph.StashAsync();

        await graph.SelectStashAsync(Assert.Single(graph.Stashes));

        Assert.NotNull(graph.SelectedStash);
        Assert.Null(graph.Selected);
        Assert.Equal(["README.md", "new.txt"], graph.SelectedChanges!.Select(change => change.Path));
        await graph.OpenDiffAsync(GitDiffSource.Commit, "new.txt", null, graph.SelectedStash!.Sha);
        Assert.Contains(graph.ActiveDiff!.Hunks.SelectMany(hunk => hunk.Lines), line => line.Text.Contains("new"));
        Assert.Contains("new", graph.ActiveVersions!.New);

        await graph.PopStashAsync(graph.SelectedStash!);

        Assert.Null(graph.SelectedStash);
        Assert.Empty(graph.Stashes);
    }

    [Fact]
    public async Task DropRequest_ConfirmDropsTheStash_AndCancelKeepsIt()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        TempRepositories.WriteFile(workspace.GetWorktreePath(repository), "a.txt", "a");
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();
        await graph.StashAsync();
        GitStashEntry stash = Assert.Single(graph.Stashes);

        graph.RequestDropStash(stash);
        Assert.Equal(stash, graph.DropRequest);
        graph.CancelDropStash();
        Assert.Null(graph.DropRequest);
        Assert.Single(graph.Stashes);

        graph.RequestDropStash(stash);
        Assert.True(await graph.ConfirmDropStashAsync());

        Assert.Null(graph.DropRequest);
        Assert.Empty(graph.Stashes);
    }

    [Fact]
    public async Task StashAsync_NothingToStash_ReportsTheProblem()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        Assert.False(await graph.StashAsync());

        Assert.NotNull(graph.StashProblem);
    }

    [Fact]
    public async Task SelectWorkingChangesAsync_StageAndCommit_AddsTheCommitAndClearsTheChanges()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        TempRepositories.WriteFile(clone, "a.txt", "a");
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        await graph.SelectWorkingChangesAsync();

        Assert.True(graph.IsWorkingChangesSelected);
        Assert.Equal("a.txt", Assert.Single(graph.UnstagedChanges).Path);
        Assert.Empty(graph.StagedChanges);
        Assert.Equal(graph.Rows[0].Commit.Sha, graph.HeadSha);

        await graph.StageAsync(graph.UnstagedChanges);

        Assert.Empty(graph.UnstagedChanges);
        Assert.Equal("a.txt", Assert.Single(graph.StagedChanges).Path);

        Assert.True(await graph.CommitAsync("Add a"));

        Assert.Equal("Add a", graph.Rows[0].Commit.Subject);
        Assert.Empty(graph.WorkingChanges!);
        Assert.False(graph.IsWorkingChangesSelected);
        Assert.Equal(graph.Rows[0].Commit.Sha, graph.Selected?.Commit.Sha);
        Assert.Null(graph.WorkingChangesProblem);
    }

    [Fact]
    public async Task CommitAsync_NothingStaged_ReportsTheProblem()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();
        await graph.SelectWorkingChangesAsync();

        Assert.False(await graph.CommitAsync("Nothing"));

        Assert.NotNull(graph.WorkingChangesProblem);
    }

    [Fact]
    public async Task OpenDiffAsync_ShowsTheDiffUntilItIsClosed()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        TempRepositories.WriteFile(clone, "README.md", "changed\n");
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        await graph.OpenDiffAsync(GitDiffSource.Unstaged, "README.md");

        Assert.NotNull(graph.ActiveDiff);
        Assert.NotEmpty(graph.ActiveDiff.Hunks);

        graph.CloseDiff();

        Assert.Null(graph.ActiveDiff);
        Assert.Null(graph.DiffTarget);
    }

    [Fact]
    public async Task UnstagedRename_ShowsBothPathsAndCanBeStaged()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        File.Move(Path.Combine(clone, "README.md"), Path.Combine(clone, "OVERVIEW.md"));
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        FileChange change = Assert.Single(graph.UnstagedChanges);
        Assert.Equal(("OVERVIEW.md", "README.md"), (change.Path, change.OldPath));

        await graph.OpenDiffAsync(GitDiffSource.Unstaged, change.Path, change.OldPath);
        Assert.Equal("README.md", graph.ActiveDiff?.OldPath);

        await graph.StageAsync([change]);

        Assert.Empty(graph.UnstagedChanges);
        FileChange staged = Assert.Single(graph.StagedChanges);
        Assert.Equal(("OVERVIEW.md", "README.md"), (staged.Path, staged.OldPath));
    }

    [Fact]
    public async Task UnstagedRename_CanBeDiscarded()
    {
        (Workspace workspace, WorkspaceRepository repository) = await CreateWorkspaceAsync();
        string clone = workspace.GetWorktreePath(repository);
        File.Move(Path.Combine(clone, "README.md"), Path.Combine(clone, "OVERVIEW.md"));
        WorkspaceGitGraph graph = _graphs.Open(workspace, repository);
        await graph.LoadAsync();

        await graph.DiscardAsync(graph.UnstagedChanges);

        Assert.Empty(graph.WorkingChanges ?? []);
        Assert.True(File.Exists(Path.Combine(clone, "README.md")));
        Assert.False(File.Exists(Path.Combine(clone, "OVERVIEW.md")));
    }

    [Fact]
    public async Task SubmoduleOnANewCommit_CanBeStagedUnstagedAndCommitted()
    {
        (WorkspaceGitGraph graph, _) = await OpenParentOfMovedSubmoduleAsync();

        FileChange change = Assert.Single(graph.UnstagedChanges);
        Assert.Equal("lib", change.Path);
        Assert.True(change.IsSubmodule);
        Assert.Empty(graph.StagedChanges);

        await graph.StageAsync([change]);

        Assert.Empty(graph.UnstagedChanges);
        Assert.Equal("lib", Assert.Single(graph.StagedChanges).Path);

        await graph.UnstageAsync(graph.StagedChanges);

        Assert.Equal("lib", Assert.Single(graph.UnstagedChanges).Path);

        await graph.StageAsync(graph.UnstagedChanges);
        Assert.True(await graph.CommitAsync("Update lib"));

        Assert.Empty(graph.WorkingChanges!);
        string head = graph.Rows[0].Commit.Sha;
        Assert.Contains(new GitRepositoryReader().ReadCommitChanges(graph.Path, head), c => c.Path == "lib");
        Assert.Equal("Update lib", graph.Rows[0].Commit.Subject);
    }

    [Fact]
    public async Task LoadAsync_AlreadyLoaded_ReadsFilesChangedWhileTheTabWasHiddenAgain()
    {
        string remote = await _repos.CreateRemoteWithSubmoduleAsync();
        string app = await _repos.CloneAsync(remote, "app", "--recurse-submodules");
        var repository = new WorkspaceRepository("app", remote, "main", "origin/main");
        WorkspaceGitGraph graph = _graphs.Open(WorkspaceAt(repository), repository);
        await graph.LoadAsync();
        await graph.SelectWorkingChangesAsync();
        Assert.Empty(graph.WorkingChanges!);

        TempRepositories.WriteFile(app, "new.txt", "new");
        await graph.LoadAsync();

        Assert.Equal("new.txt", Assert.Single(graph.WorkingChanges!).Path);
    }

    [Fact]
    public async Task SubmoduleWithOnlyUncommittedFiles_HasNothingToStage()
    {
        string remote = await _repos.CreateRemoteWithSubmoduleAsync();
        string app = await _repos.CloneAsync(remote, "app", "--recurse-submodules");
        TempRepositories.WriteFile(Path.Combine(app, "lib"), "scratch.txt", "scratch");
        var repository = new WorkspaceRepository("app", remote, "main", "origin/main");
        WorkspaceGitGraph graph = _graphs.Open(WorkspaceAt(repository), repository);
        await graph.LoadAsync();
        await graph.SelectWorkingChangesAsync();

        Assert.Empty(graph.WorkingChanges!);
    }

    [Fact]
    public async Task OpenDiffAsync_SubmodulePointer_ShowsTheOldAndNewCommits()
    {
        (WorkspaceGitGraph graph, string lib) = await OpenParentOfMovedSubmoduleAsync();
        string newSha = new GitRepositoryReader().ReadHistory(lib, new HistoryOptions { MaxCount = 1 })[0].Sha;

        await graph.OpenDiffAsync(GitDiffSource.Unstaged, "lib");

        DiffHunk hunk = Assert.Single(graph.ActiveDiff!.Hunks);
        Assert.Contains(hunk.Lines, l => l.Kind == DiffLineKind.Removed && l.Text.StartsWith("Subproject commit "));
        Assert.Contains(hunk.Lines, l => l.Kind == DiffLineKind.Added && l.Text == $"Subproject commit {newSha}");

        await graph.StageAsync(graph.UnstagedChanges);
        await graph.OpenDiffAsync(GitDiffSource.Staged, "lib");

        Assert.Contains(graph.ActiveDiff!.Hunks[0].Lines, l => l.Kind == DiffLineKind.Added && l.Text == $"Subproject commit {newSha}");
    }

    // A clone with its submodule checked out, where the submodule has a commit the clone doesn't record yet.
    private async Task<(WorkspaceGitGraph Graph, string Lib)> OpenParentOfMovedSubmoduleAsync()
    {
        string remote = await _repos.CreateRemoteWithSubmoduleAsync();
        string app = await _repos.CloneAsync(remote, "app", "--recurse-submodules");
        string lib = Path.Combine(app, "lib");
        await _repos.CommitFileAsync(lib, "more.txt", "more", "Move lib on");
        var repository = new WorkspaceRepository("app", remote, "main", "origin/main");
        WorkspaceGitGraph graph = _graphs.Open(WorkspaceAt(repository), repository);
        await graph.LoadAsync();
        await graph.SelectWorkingChangesAsync();
        return (graph, lib);
    }

    private static string[] Subjects(WorkspaceGitGraph graph) => [.. graph.Rows.Select(row => row.Commit.Subject)];

    private async Task<(Workspace, WorkspaceRepository)> CreateWorkspaceAsync()
    {
        string remote = await _repos.CreateRemoteAsync("repo");
        await _repos.CloneAsync(remote, "clone");
        var repository = new WorkspaceRepository("clone", remote, "main", "origin/main");
        return (WorkspaceAt(repository), repository);
    }

    private Workspace WorkspaceAt(WorkspaceRepository repository) => new()
    {
        Id = "workspace",
        Name = "workspace",
        Folder = _repos.Root,
        Repositories = [repository],
    };
}
