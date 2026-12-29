using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Tests.Git;

public sealed class GitRepositoryReaderSearchTests : IAsyncLifetime
{
    private static readonly HistoryOptions Head = new() { StartingPoints = ["HEAD"] };

    private readonly TempRepositories _repos = new();
    private readonly GitRepositoryReader _reader = new();
    private string _path = "";
    private string _initial = "";
    private string _fix = "";
    private string _latest = "";
    private string _other = "";

    public async ValueTask InitializeAsync()
    {
        _path = _repos.PathTo("app");
        await _repos.RunAsync(_repos.Root, "init", _path);
        _initial = await CommitAsync("Initial commit");
        await _repos.RunAsync(_path, "tag", "-a", "v1.0", "-m", "Release");
        _fix = await CommitAsync("Fix the Parser\n\nIt dropped the last token.");
        await _repos.RunAsync(_path, "switch", "-c", "feature/search");
        _other = await CommitAsync("Start searching the parser");
        await _repos.RunAsync(_path, "switch", "main");
        _latest = await CommitAsync("Tidy up");
    }

    public ValueTask DisposeAsync()
    {
        _repos.Dispose();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("parser")]
    [InlineData("last TOKEN")]
    public void SearchHistory_Message_MatchesSubjectAndBodyIgnoringCase(string query)
    {
        GitSearchResult result = Search(query);

        Assert.Equal([_fix], result.Shas);
        Assert.False(result.IsOutsideOptions);
    }

    [Fact]
    public void SearchHistory_SeveralMatches_AreNewestFirst()
    {
        GitSearchResult result = Search("i", new HistoryOptions { AllRefs = true });

        Assert.Equal(4, result.Shas.Count);
        Assert.Equal(_initial, result.Shas[^1]);
    }

    [Fact]
    public void SearchHistory_FullOrPartialHash_FindsTheCommit()
    {
        Assert.Equal([_fix], Search(_fix).Shas);
        Assert.Equal([_fix], Search(_fix[..8].ToUpperInvariant()).Shas);
    }

    [Theory]
    [InlineData("v1.0")]
    [InlineData("v1")]
    public void SearchHistory_FullOrPartialTag_FindsItsCommit(string query) =>
        Assert.Equal([_initial], Search(query).Shas);

    [Fact]
    public void SearchHistory_ExactName_IgnoresOtherMatches()
    {
        // "main" is also in this commit's message.
        Assert.Equal([_latest], Search("main").Shas);
    }

    [Theory]
    [InlineData("feature/search")]
    [InlineData("Start searching")]
    [InlineData("FEATURE")]
    public void SearchHistory_OnlyOnAnotherBranch_FindsItOutsideTheOptions(string query)
    {
        GitSearchResult result = Search(query);

        Assert.Equal([_other], result.Shas);
        Assert.True(result.IsOutsideOptions);
    }

    [Fact]
    public void SearchHistory_FullHashOnAnotherBranch_FindsItOutsideTheOptions()
    {
        GitSearchResult result = Search(_other);

        Assert.Equal([_other], result.Shas);
        Assert.True(result.IsOutsideOptions);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nothing like this")]
    public void SearchHistory_NoMatch_FindsNothing(string query)
    {
        GitSearchResult result = Search(query);

        Assert.Empty(result.Shas);
        Assert.False(result.IsOutsideOptions);
    }

    [Fact]
    public void SearchHistory_Cancelled_Throws() =>
        Assert.Throws<OperationCanceledException>(
            () => _reader.SearchHistory(_path, "parser", Head, new CancellationToken(canceled: true)));

    private GitSearchResult Search(string query, HistoryOptions? options = null) =>
        _reader.SearchHistory(_path, query, options ?? Head, TestContext.Current.CancellationToken);

    private async Task<string> CommitAsync(string message)
    {
        await _repos.CommitFileAsync(_path, $"{Guid.NewGuid():N}.txt", message, message);
        return _reader.ReadRefs(_path).HeadSha!;
    }
}
