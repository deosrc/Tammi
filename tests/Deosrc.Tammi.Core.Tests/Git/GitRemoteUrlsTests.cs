using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Tests.Git;

public sealed class GitRemoteUrlsTests
{
    [Theory]
    [InlineData("https://github.com/acme/api.git", "acme")]
    [InlineData("https://github.com/acme/api", "acme")]
    [InlineData("https://github.com/acme/api/", "acme")]
    [InlineData("https://user@github.example.com:8443/scm/acme/api.git?x=1", "acme")]
    [InlineData("ssh://git@github.com/acme/api.git", "acme")]
    [InlineData("ssh://git@github.com:2222/acme/api.git", "acme")]
    [InlineData("git@github.com:acme/api.git", "acme")]
    [InlineData("github.com:acme/api", "acme")]
    [InlineData("/srv/git/acme/api.git", "acme")]
    [InlineData("../acme/api", "acme")]
    [InlineData(@"C:\repos\acme\api", "acme")]
    [InlineData("file:///srv/git/acme/api.git", "acme")]
    public void GetOwner_ReadsPartBeforeRepositoryName(string url, string owner)
    {
        Assert.Equal(owner, GitRemoteUrls.GetOwner(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("api")]
    [InlineData("git@github.com:api.git")]
    [InlineData("https://github.com/api")]
    [InlineData("https://github.com")]
    public void GetOwner_NoOwner_IsNull(string? url)
    {
        Assert.Null(GitRemoteUrls.GetOwner(url));
    }

    [Theory]
    [InlineData("https://github.com/acme/api.git")]
    [InlineData("https://github.com/acme/api")]
    [InlineData("https://github.com/Acme/API/")]
    [InlineData("https://user:token@github.com/acme/api.git")]
    [InlineData("git@github.com:acme/api.git")]
    [InlineData("git@github.com:acme/api")]
    [InlineData("ssh://git@github.com/acme/api.git")]
    [InlineData("ssh://git@github.com:22/acme/api.git")]
    public void IsSameRepository_SameHostAndPath_Matches(string url)
    {
        Assert.True(GitRemoteUrls.IsSameRepository(url, "https://github.com/acme/api"));
    }

    [Theory]
    [InlineData("https://github.com/acme/web.git")]
    [InlineData("https://github.com/other/api.git")]
    [InlineData("https://gitlab.com/acme/api.git")]
    [InlineData("git@github.example.com:acme/api.git")]
    [InlineData("/srv/git/acme/api.git")]
    [InlineData("file:///github.com/acme/api.git")]
    [InlineData("")]
    [InlineData(null)]
    public void IsSameRepository_Different_DoesNotMatch(string? url)
    {
        Assert.False(GitRemoteUrls.IsSameRepository(url, "https://github.com/acme/api"));
    }

    [Theory]
    [InlineData("https://github.com/acme/api.git", "github.com", "acme/api")]
    [InlineData("https://user@github.example.com:8443/acme/api/?x=1", "github.example.com", "acme/api")]
    [InlineData("ssh://git@github.com:2222/acme/api.git", "github.com", "acme/api")]
    [InlineData("git@github.com:acme/api.git", "github.com", "acme/api")]
    [InlineData("https://bitbucket.example.com/scm/acme/api.git", "bitbucket.example.com", "scm/acme/api")]
    public void TryGetHostAndPath_ReadsTheHostAndPath(string url, string host, string path)
    {
        Assert.True(GitRemoteUrls.TryGetHostAndPath(url, out string? actualHost, out string? actualPath));
        Assert.Equal((host, path), (actualHost, actualPath));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/srv/git/acme/api.git")]
    [InlineData(@"C:\repos\acme\api")]
    [InlineData("file:///srv/git/acme/api.git")]
    [InlineData("https://github.com/")]
    public void TryGetHostAndPath_WithoutAHostAndPath_ReturnsFalse(string? url)
    {
        Assert.False(GitRemoteUrls.TryGetHostAndPath(url, out _, out _));
    }

    [Theory]
    [InlineData("git@github.com:acme/api.git", true, false)]
    [InlineData("ssh://git@github.com/acme/api.git", true, false)]
    [InlineData("https://github.com/acme/api.git", false, true)]
    [InlineData("http://example.com/acme/api.git", false, true)]
    [InlineData("/srv/git/acme/api.git", false, false)]
    [InlineData("file:///srv/git/acme/api.git", false, false)]
    [InlineData(null, false, false)]
    public void IsSshAndIsHttp_TellTheProtocolOfAUrl(string? url, bool ssh, bool http)
    {
        Assert.Equal(ssh, GitRemoteUrls.IsSsh(url));
        Assert.Equal(http, GitRemoteUrls.IsHttp(url));
    }
}
