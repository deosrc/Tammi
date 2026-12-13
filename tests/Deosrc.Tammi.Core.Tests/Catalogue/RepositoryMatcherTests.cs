using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;

namespace Deosrc.Tammi.Core.Tests.Catalogue;

public class RepositoryMatcherTests
{
    private static readonly IntegrationRepository Api = GitHub("github", "github.com", "acme", "api");

    [Theory]
    [InlineData("https://github.com/acme/api.git")]
    [InlineData("https://github.com/acme/api")]
    [InlineData("https://user@github.com/acme/api.git")]
    [InlineData("HTTPS://GitHub.com/Acme/API.git")]
    [InlineData("git@github.com:acme/api.git")]
    [InlineData("git@github.com:acme/api")]
    [InlineData("ssh://git@github.com/acme/api.git")]
    [InlineData("ssh://git@github.com:22/acme/api.git")]
    public void Match_MatchesHttpsAndSshForms(string remoteUrl)
    {
        var matched = RepositoryMatcher.Match([Clone("api", new GitRemote("origin", remoteUrl))], [Api]);

        Assert.Equal([Api], Assert.Single(matched.LocalRepositories).IntegrationRepositories);
        Assert.Empty(matched.RemoteOnlyRepositories);
    }

    [Theory]
    [InlineData("https://github.com/acme/web.git")]
    [InlineData("https://gitlab.com/acme/api.git")]
    [InlineData("https://github.com/other/api.git")]
    [InlineData("/home/me/src/api")]
    public void Match_OtherRepository_DoesNotMatch(string remoteUrl)
    {
        var matched = RepositoryMatcher.Match([Clone("api", new GitRemote("origin", remoteUrl))], [Api]);

        Assert.Empty(Assert.Single(matched.LocalRepositories).IntegrationRepositories);
        Assert.Equal([Api], Assert.Single(matched.RemoteOnlyRepositories).IntegrationRepositories);
    }

    [Fact]
    public void Match_ForkWithUpstream_MatchesTheForkAndItsUpstream()
    {
        var fork = GitHub("github", "github.com", "me", "api");
        var clone = Clone(
            "api",
            new GitRemote("origin", "git@github.com:me/api.git"),
            new GitRemote("upstream", "https://github.com/acme/api.git"));

        var matched = RepositoryMatcher.Match([clone], [Api, fork]);

        Assert.Equal([Api, fork], Assert.Single(matched.LocalRepositories).IntegrationRepositories);
        Assert.Empty(matched.RemoteOnlyRepositories);
    }

    [Fact]
    public void Match_MatchesAPushUrl()
    {
        var clone = Clone("api", new GitRemote("origin", "/mnt/mirror/api.git", "git@github.com:acme/api.git"));

        var matched = RepositoryMatcher.Match([clone], [Api]);

        Assert.Equal([Api], Assert.Single(matched.LocalRepositories).IntegrationRepositories);
    }

    [Fact]
    public void Match_CloneMatchedBySeveralIntegrations_IsOneEntryWithAllOfThem()
    {
        var enterprise = GitHub("github-enterprise", "github.acme.com", "platform", "api");
        var clone = Clone(
            "api",
            new GitRemote("origin", "https://github.acme.com/platform/api.git"),
            new GitRemote("public", "git@github.com:acme/api.git"));

        var matched = RepositoryMatcher.Match([clone], [Api, enterprise]);

        var repository = Assert.Single(matched.LocalRepositories);
        Assert.Equal([Api, enterprise], repository.IntegrationRepositories);
        Assert.Empty(matched.RemoteOnlyRepositories);
    }

    [Fact]
    public void Match_SeveralClonesOfTheRepository_EachMatchesIt()
    {
        var first = Clone("api", new GitRemote("origin", "https://github.com/acme/api.git"));
        var second = Clone("api-copy", new GitRemote("origin", "git@github.com:acme/api.git"));

        var matched = RepositoryMatcher.Match([first, second], [Api]);

        Assert.All(matched.LocalRepositories, repository => Assert.Equal([Api], repository.IntegrationRepositories));
        Assert.Empty(matched.RemoteOnlyRepositories);
    }

    [Fact]
    public void Match_KeepsTheClonesInOrder()
    {
        var clones = new[] { Clone("web"), Clone("api"), Clone("tool") };

        var matched = RepositoryMatcher.Match(clones, []);

        Assert.Equal(["web", "api", "tool"], matched.LocalRepositories.Select(repository => repository.Name));
    }

    [Fact]
    public void Match_RemoteOnlyRepositories_AreInNameOrder()
    {
        var web = GitHub("github", "github.com", "acme", "web");
        var tool = GitHub("github", "github.com", "acme", "Tool");

        var matched = RepositoryMatcher.Match([], [web, Api, tool]);

        Assert.Equal(["api", "Tool", "web"], matched.RemoteOnlyRepositories.Select(repository => repository.Name));
    }

    [Fact]
    public void Match_SameRepositoryFromTwoIntegrations_IsOneRemoteOnlyRepository()
    {
        var again = GitHub("github-second-account", "github.com", "acme", "api");

        var matched = RepositoryMatcher.Match([], [Api, again]);

        var repository = Assert.Single(matched.RemoteOnlyRepositories);
        Assert.Equal([Api, again], repository.IntegrationRepositories);
        Assert.Equal("github:acme/api", repository.Key);
    }

    [Fact]
    public void Match_ReplacesTheClonesEarlierIntegrationRepositories()
    {
        var clone = Clone("api") with { IntegrationRepositories = [Api] };

        var matched = RepositoryMatcher.Match([clone], []);

        Assert.Empty(Assert.Single(matched.LocalRepositories).IntegrationRepositories);
    }

    private static CatalogueRepository Clone(string name, params GitRemote[] remotes) =>
        new() { Path = Path.Combine(Path.GetTempPath(), "clones", name), Remotes = remotes };

    private static IntegrationRepository GitHub(string source, string host, string owner, string name) =>
        new(source, owner, name, [$"https://{host}/{owner}/{name}.git", $"git@{host}:{owner}/{name}.git"]);
}
