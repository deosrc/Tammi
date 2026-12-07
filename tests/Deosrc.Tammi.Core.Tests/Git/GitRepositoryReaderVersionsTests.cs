using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Tests.Git;

public sealed class GitRepositoryReaderVersionsTests : IDisposable
{
    private readonly TempRepositories _repos = new();
    private readonly GitRepositoryReader _reader = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _repos.Dispose();

    [Fact]
    public async Task Unstaged_ComparesTheWorkingFileWithTheIndex()
    {
        string clone = await CloneAsync();
        await _repos.CommitFileAsync(clone, "f.txt", "one\n", "Add f");
        TempRepositories.WriteFile(clone, "f.txt", "two\n");
        await _repos.RunAsync(clone, "add", "f.txt");
        TempRepositories.WriteFile(clone, "f.txt", "three\n");

        Assert.Equal(new FileVersions("two\n", "three\n"), _reader.ReadVersions(clone, GitDiffSource.Unstaged, "f.txt"));
        Assert.Equal(new FileVersions("one\n", "two\n"), _reader.ReadVersions(clone, GitDiffSource.Staged, "f.txt"));
    }

    [Fact]
    public async Task Unstaged_UntrackedAndDeletedFiles_HaveAnEmptySide()
    {
        string clone = await CloneAsync();
        await _repos.CommitFileAsync(clone, "gone.txt", "old\n", "Add gone");
        File.Delete(Path.Combine(clone, "gone.txt"));
        TempRepositories.WriteFile(clone, "new.txt", "new\n");

        Assert.Equal(new FileVersions("old\n", ""), _reader.ReadVersions(clone, GitDiffSource.Unstaged, "gone.txt"));
        Assert.Equal(new FileVersions("", "new\n"), _reader.ReadVersions(clone, GitDiffSource.Unstaged, "new.txt"));
    }

    [Fact]
    public async Task Unstaged_WithAutoCrlf_ReadsTheWorkingFileAsGitStoresIt()
    {
        string clone = await CloneAsync();
        await _repos.CommitFileAsync(clone, "f.txt", "one\ntwo\n", "Add f");
        await _repos.RunAsync(clone, "config", "core.autocrlf", "true");
        TempRepositories.WriteFile(clone, "f.txt", "one\r\nTWO\r\n");

        Assert.Equal("one\nTWO\n", _reader.ReadVersions(clone, GitDiffSource.Unstaged, "f.txt").New);
    }

    [Fact]
    public async Task Staged_Rename_ReadsTheOldPath()
    {
        string clone = await CloneAsync();
        await _repos.CommitFileAsync(clone, "old.txt", "text\n", "Add old");
        await _repos.RunAsync(clone, "mv", "old.txt", "new.txt");

        Assert.Equal(
            new FileVersions("text\n", "text\n"),
            _reader.ReadVersions(clone, GitDiffSource.Staged, "new.txt", oldPath: "old.txt"));
    }

    [Fact]
    public async Task Commit_ComparesWithTheFirstParent()
    {
        string clone = await CloneAsync();
        await _repos.CommitFileAsync(clone, "f.txt", "one\n", "Add f");
        string added = Head(clone);
        await _repos.CommitFileAsync(clone, "f.txt", "two\n", "Change f");

        Assert.Equal(new FileVersions("one\n", "two\n"), _reader.ReadVersions(clone, GitDiffSource.Commit, "f.txt", sha: Head(clone)));
        Assert.Equal(new FileVersions("", "one\n"), _reader.ReadVersions(clone, GitDiffSource.Commit, "f.txt", sha: added));
    }

    [Fact]
    public async Task Commit_NewFileInAStash_IsRead()
    {
        string clone = await CloneAsync();
        TempRepositories.WriteFile(clone, "new.txt", "new\n");
        await _repos.RunAsync(clone, "stash", "push", "--include-untracked");
        string stash = (await _repos.Git.RunAsync(clone, ["rev-parse", "stash@{0}"], cancellationToken: Ct)).StandardOutput.Trim();

        Assert.Equal(new FileVersions("", "new\n"), _reader.ReadVersions(clone, GitDiffSource.Commit, "new.txt", sha: stash));
    }

    [Fact]
    public async Task ConflictSides_CompareEachSideWithTheCommonAncestor()
    {
        string clone = await CloneAsync();
        await _repos.CommitFileAsync(clone, "f.txt", "base\n", "Add f");
        await _repos.RunAsync(clone, "checkout", "-b", "other");
        await _repos.CommitFileAsync(clone, "f.txt", "theirs\n", "Theirs");
        await _repos.RunAsync(clone, "checkout", "-");
        await _repos.CommitFileAsync(clone, "f.txt", "ours\n", "Ours");
        await _repos.Git.RunAsync(clone, ["merge", "other"], new GitCommandOptions { ThrowOnError = false }, Ct);

        Assert.Equal(new FileVersions("base\n", "ours\n"), _reader.ReadVersions(clone, GitDiffSource.ConflictOurs, "f.txt"));
        Assert.Equal(new FileVersions("base\n", "theirs\n"), _reader.ReadVersions(clone, GitDiffSource.ConflictTheirs, "f.txt"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileOverTheLimit_IsFlaggedAndNotRead(bool staged)
    {
        string clone = await CloneAsync();
        TempRepositories.WriteFile(clone, "big.txt", new string('a', (int)FileVersions.MaxBytes + 1));
        if (staged)
        {
            await _repos.RunAsync(clone, "add", "big.txt");
        }

        GitDiffSource source = staged ? GitDiffSource.Staged : GitDiffSource.Unstaged;

        Assert.Equal(new FileVersions("", "", IsTooLarge: true), _reader.ReadVersions(clone, source, "big.txt"));
    }

    private string Head(string clone) => _reader.ReadHistory(clone, new HistoryOptions { MaxCount = 1 })[0].Sha;

    private async Task<string> CloneAsync()
    {
        string remote = await _repos.CreateRemoteAsync("repo");
        return await _repos.CloneAsync(remote, "clone");
    }
}
