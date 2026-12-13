using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Tests.Git;

/// <summary>
/// What <see cref="GitWorktreeService"/> does for a repository that isn't cloned yet, and for a clone in a Workspace
/// Folder.
/// </summary>
public sealed class GitWorktreeServiceCloneTests : IDisposable
{
    private readonly TempRepositories _repos = new();
    private readonly GitWorktreeService _worktrees;

    public GitWorktreeServiceCloneTests()
    {
        _worktrees = new GitWorktreeService(_repos.Git, new GitRepositoryReader());
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _repos.Dispose();

    [Fact]
    public async Task ListRemoteBranches_ListsBranchesAndTheDefault()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        string seed = _repos.PathTo("api-seed");
        await _repos.RunAsync(seed, "switch", "-c", "feature/login");
        await _repos.RunAsync(seed, "push", "origin", "feature/login");
        await _repos.RunAsync(seed, "tag", "v1");
        await _repos.RunAsync(seed, "push", "origin", "v1");

        var branches = await _worktrees.ListRemoteBranchesAsync(remote, Token);

        Assert.Equal("main", branches.DefaultBranch);
        Assert.Equal(["feature/login", "main"], branches.Branches);
    }

    [Fact]
    public async Task ListRemoteBranches_MissingRemote_Throws()
    {
        await Assert.ThrowsAnyAsync<GitException>(() => _worktrees.ListRemoteBranchesAsync(_repos.PathTo("missing.git"), Token));
    }

    [Fact]
    public async Task ListRemoteBranches_UrlLikeAnOption_Throws()
    {
        await Assert.ThrowsAnyAsync<GitException>(() => _worktrees.ListRemoteBranchesAsync("--upload-pack=evil", Token));
    }

    [Fact]
    public async Task Clone_ChecksOutTheDefaultBranch()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        string path = _repos.PathTo("workspace/api");
        Directory.CreateDirectory(_repos.PathTo("workspace"));
        await _worktrees.CloneAsync(remote, path, cancellationToken: Token);

        Assert.True(File.Exists(Path.Combine(path, "README.md")));
        Assert.Equal(WorktreeHealth.Healthy, _worktrees.CheckClone(path).Health);
        Assert.Equal(path, _worktrees.CheckClone(path).RepositoryPath);
    }

    [Fact]
    public async Task SwitchBranch_NewBranch_StartsFromTheStartPointWithoutTracking()
    {
        string clone = await _repos.CloneAsync(await _repos.CreateRemoteAsync("api"), "api");

        await _worktrees.SwitchBranchAsync(clone, "fix", "origin/main", track: false, Token);

        var status = new GitRepositoryReader().ReadStatus(clone);
        Assert.Equal("fix", status.Branch);
        Assert.Null(status.Upstream);
    }

    [Fact]
    public void CheckClone_MissingOrNotARepository()
    {
        Assert.Equal(WorktreeHealth.Missing, _worktrees.CheckClone(_repos.PathTo("missing")).Health);
        Directory.CreateDirectory(_repos.PathTo("plain"));
        Assert.Equal(WorktreeHealth.NotAWorktree, _worktrees.CheckClone(_repos.PathTo("plain")).Health);
    }
}
