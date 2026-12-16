using Microsoft.Extensions.Time.Testing;
using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Tests.Git;

namespace Deosrc.Tammi.Core.Tests.Catalogue;

public sealed class RepositoryClonerTests : IDisposable
{
    // The URL the integration lists. Git is told to fetch it from a local bare repository instead, so the clone's
    // remote keeps this URL and matches the integration repository.
    private const string ApiUrl = "https://example.invalid/acme/api.git";

    private readonly TempRepositories _repos = new();
    private readonly SettingsStore _settings;
    private readonly IntegrationRegistry _integrations = new([]);
    private readonly RepositoryCatalogue _catalogue;
    private readonly RepositoryCloner _cloner;

    public RepositoryClonerTests()
    {
        Directory.CreateDirectory(Monitored);
        _settings = new SettingsStore(_repos.PathTo("config"), []);
        _catalogue = new RepositoryCatalogue(
            _settings,
            _integrations,
            new GitRepositoryReader(),
            new FakeFileSystemWatchService(),
            new FakeTimeProvider());
        _cloner = new RepositoryCloner(_repos.Git, _settings, _catalogue);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private string Monitored => _repos.PathTo("monitored");

    public void Dispose()
    {
        _catalogue.Dispose();
        _repos.Dispose();
    }

    [Fact]
    public async Task CloneAsync_InAMonitoredFolder_MakesTheRemoteOnlyRepositoryALocalRepository_ListedOnce()
    {
        await CreateApiRemoteAsync();
        await SetMonitoredFoldersAsync([Monitored]);
        var remoteOnly = Assert.Single((await _catalogue.GetAsync(CancellationToken)).RemoteOnlyRepositories);

        string path = await _cloner.CloneAsync(
            new RepositoryCloneRequest(RepositoryCloner.CloneUrlOf(remoteOnly, CloneProtocol.Https)!, Monitored, "api"),
            cancellationToken: CancellationToken);

        Assert.Equal(Path.Combine(Monitored, "api"), path);
        Assert.True(File.Exists(Path.Combine(path, "README.md")));
        var catalogue = _catalogue.Current;
        Assert.Empty(catalogue.RemoteOnlyRepositories);
        var local = Assert.Single(catalogue.Repositories);
        Assert.Equal(path, local.Path);
        Assert.Equal("acme/api", Assert.Single(local.IntegrationRepositories).FullName);
        Assert.Empty(_settings.Current.Git.LocalRepositories);
    }

    [Fact]
    public async Task CloneAsync_OutsideTheMonitoredFolders_AddsAManuallyAddedLocalRepository()
    {
        await CreateApiRemoteAsync();
        await SetMonitoredFoldersAsync([Monitored]);
        await _catalogue.GetAsync(CancellationToken);
        string elsewhere = _repos.PathTo(Path.Combine("elsewhere", "new"));

        string path = await _cloner.CloneAsync(
            new RepositoryCloneRequest(ApiUrl, elsewhere, "my-api"),
            cancellationToken: CancellationToken);

        Assert.Equal(Path.Combine(elsewhere, "my-api"), path);
        Assert.Equal([path], _settings.Current.Git.LocalRepositories);
        var local = Assert.Single(_catalogue.Current.Repositories);
        Assert.Equal(path, local.Path);
        Assert.True(local.IsManuallyAdded);
        Assert.Empty(_catalogue.Current.RemoteOnlyRepositories);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CloneAsync_Sha256Repository_KeepsTheCloneAndSaysItCantBeUsed(bool monitored)
    {
        string source = await _repos.CreateSha256RepositoryAsync("source");
        await SetMonitoredFoldersAsync([Monitored]);
        await _catalogue.GetAsync(CancellationToken);
        string parent = monitored ? Monitored : _repos.PathTo("elsewhere");

        var ex = await Assert.ThrowsAsync<RepositoryCloneException>(() => _cloner.CloneAsync(
            new RepositoryCloneRequest(source, parent, "api"),
            cancellationToken: CancellationToken));

        string path = Path.Combine(parent, "api");
        Assert.Contains("SHA-256", ex.Message, StringComparison.Ordinal);
        Assert.Contains(path, ex.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(path, "README.md")));
        Assert.Empty(_settings.Current.Git.LocalRepositories);
        Assert.Empty(_catalogue.Current.Repositories);
        // A Monitored Folder's scan finds it anyway, and says why it isn't listed.
        if (monitored)
        {
            Assert.Contains("SHA-256", Assert.Single(_catalogue.Current.Problems).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task CloneAsync_WhenTheFolderExists_ThrowsAndChangesNothing()
    {
        await CreateApiRemoteAsync();
        string existing = Path.Combine(Monitored, "api");
        Directory.CreateDirectory(existing);
        File.WriteAllText(Path.Combine(existing, "keep.txt"), "keep");

        var ex = await Assert.ThrowsAsync<RepositoryCloneException>(() => _cloner.CloneAsync(
            new RepositoryCloneRequest(ApiUrl, Monitored, "api"),
            cancellationToken: CancellationToken));

        Assert.Contains("already exists", ex.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(existing, "keep.txt")));
    }

    [Fact]
    public async Task CloneAsync_WhenGitFails_RemovesThePartialCloneAndTheFoldersCreatedForIt()
    {
        string parent = _repos.PathTo(Path.Combine("new", "deeper"));

        var ex = await Assert.ThrowsAsync<RepositoryCloneException>(() => _cloner.CloneAsync(
            new RepositoryCloneRequest(_repos.PathTo("missing.git"), parent, "api"),
            cancellationToken: CancellationToken));

        Assert.False(ex.WasCancelled);
        Assert.Empty(ex.CleanupProblems);
        Assert.False(Directory.Exists(_repos.PathTo("new")));
        Assert.Empty(_settings.Current.Git.LocalRepositories);
    }

    [Fact]
    public async Task CloneAsync_WhenCancelled_RemovesThePartialClone()
    {
        await CreateApiRemoteAsync();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);

        // Cancelled once git has started ("Cloning into 'api'..."), so its process is stopped.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _cloner.CloneAsync(
            new RepositoryCloneRequest(ApiUrl, Monitored, "api"),
            new CancelOnReport(cancellation),
            cancellation.Token));

        Assert.False(Directory.Exists(Path.Combine(Monitored, "api")));
        Assert.Empty(_settings.Current.Git.LocalRepositories);
    }

    [Fact]
    public void CloneUrlOf_ChoosesTheSshOrHttpsUrl()
    {
        var repository = new RemoteOnlyRepository(
        [
            new IntegrationRepository("github", "acme", "api", ["https://github.com/acme/api.git", "git@github.com:acme/api.git"]),
        ]);

        Assert.Equal("git@github.com:acme/api.git", RepositoryCloner.CloneUrlOf(repository, CloneProtocol.Ssh));
        Assert.Equal("https://github.com/acme/api.git", RepositoryCloner.CloneUrlOf(repository, CloneProtocol.Https));
    }

    [Fact]
    public void CloneUrlOf_WithoutAUrlOfThatKind_ReturnsNull()
    {
        var repository = new RemoteOnlyRepository(
            [new IntegrationRepository("github", "acme", "api", ["https://github.com/acme/api.git"])]);

        Assert.Null(RepositoryCloner.CloneUrlOf(repository, CloneProtocol.Ssh));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("a/b")]
    [InlineData("api.")]
    [InlineData("CON")]
    public void CheckFolderName_RejectsNamesThatCanNotBeAFolder(string? name)
    {
        Assert.NotNull(RepositoryCloner.CheckFolderName(name));
    }

    [Fact]
    public void CheckParentFolder_RequiresAFullPath()
    {
        Assert.NotNull(RepositoryCloner.CheckParentFolder("relative/folder"));
        Assert.Null(RepositoryCloner.CheckParentFolder(_repos.PathTo("not-yet")));
    }

    [Fact]
    public void MonitoredFolderOf_SaysWhichMonitoredFolderFindsTheClone()
    {
        var settings = new GitSettings { MonitoredFolders = [Monitored] };

        Assert.Equal(Monitored, RepositoryCloner.MonitoredFolderOf(Path.Combine(Monitored, "acme", "api"), settings));
        Assert.Null(RepositoryCloner.MonitoredFolderOf(_repos.PathTo("elsewhere"), settings));
    }

    /// <summary>
    /// Creates the bare repository <see cref="ApiUrl"/> is fetched from, and an integration that lists it.
    /// </summary>
    private async Task CreateApiRemoteAsync()
    {
        string remote = await _repos.CreateRemoteAsync("api");
        await File.AppendAllTextAsync(
            _repos.PathTo(".gitconfig"),
            $"\n[url \"{remote.Replace('\\', '/')}\"]\n    insteadOf = {ApiUrl}\n",
            CancellationToken);
        var integration = new HeldRepositoryIntegration(
            "held",
            new IntegrationRepository("held", "acme", "api", [ApiUrl, "git@example.invalid:acme/api.git"]));
        integration.Release();
        _integrations.Add(integration);
    }

    private Task SetMonitoredFoldersAsync(IReadOnlyList<string> folders) =>
        _settings.UpdateAsync(
            settings => settings with { Git = settings.Git with { MonitoredFolders = folders } },
            CancellationToken);

    private sealed class CancelOnReport(CancellationTokenSource cancellation) : IProgress<string>
    {
        public void Report(string value) => cancellation.Cancel();
    }
}
