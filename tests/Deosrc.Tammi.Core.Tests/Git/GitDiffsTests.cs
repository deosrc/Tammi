using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Tests.Git;

public sealed class GitDiffsTests : IDisposable
{
    private readonly TempRepositories _repos = new();
    private readonly GitDiffs _diffs;

    public GitDiffsTests() => _diffs = new GitDiffs(new GitRepositoryReader(), _repos.Git);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _repos.Dispose();

    [Fact]
    public async Task ContextLines_AreUsed()
    {
        string clone = await CloneAsync();
        await _repos.CommitFileAsync(clone, "f.txt", "1\n2\n3\n4\n5\n", "Add f");
        TempRepositories.WriteFile(clone, "f.txt", "1\n2\nX\n4\n5\n");

        FileDiff diff = await _diffs.ReadAsync(clone, GitDiffSource.Unstaged, "f.txt", new GitDiffOptions(ContextLines: 0), cancellationToken: Ct);

        Assert.Equal(2, Assert.Single(diff.Hunks).Lines.Count);
    }

    private async Task<string> CloneAsync()
    {
        string remote = await _repos.CreateRemoteAsync("repo");
        return await _repos.CloneAsync(remote, "clone");
    }
}
