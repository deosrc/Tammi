using Bunit;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Workspaces;
using Deosrc.Tammi.UI.Workspaces;
using LibGit2Sharp;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Deosrc.Tammi.UI.Tests.Workspaces;

public sealed class GitGraphSearchTests : BunitContext
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tammi-tests", Guid.NewGuid().ToString("N"));
    private readonly WorkspaceGitGraphs _graphs;
    private readonly WorkspaceGitGraph _graph;
    private int _shown;

    public GitGraphSearchTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();

        var path = Path.Combine(_root, "app");
        Repository.Init(path);
        using (var repository = new Repository(path))
        {
            var author = new Signature("Tammi Tests", "tests@tammi.invalid", DateTimeOffset.Now);
            var options = new CommitOptions { AllowEmptyCommit = true };
            repository.Commit("Add a thing", author, author, options);
            repository.Commit("Add another thing", author, author, options);
        }

        var git = new GitCli(new GitCliOptions());
        var reader = new GitRepositoryReader();
        _graphs = new WorkspaceGitGraphs(reader, new GitWorkingTree(git), new GitSync(git), new GitTags(git), new GitBranches(git), new GitStash(git), new GitDiffs(reader, git), new SettingsStore(new TestAppPaths(Path.Combine(_root, "data"))));
        _graph = _graphs.OpenRepository(path);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _graphs.Dispose();
            if (Directory.Exists(_root))
            {
                // Git's object files are read-only, which Windows won't delete.
                foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(_root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Enter_Searches_ThenMovesBetweenMatches()
    {
        await _graph.LoadAsync();
        var search = Render<GitGraphSearch>(parameters => parameters
            .Add(component => component.Graph, _graph)
            .Add(component => component.OnMatchShown, () => _shown++));
        Assert.Empty(search.FindAll("fluent-text-input"));
        await search.Find(".git-graph-find-toggle").ClickAsync(new MouseEventArgs());
        search.Find("fluent-text-input").Change("thing");

        await PressAsync(search, "Enter");
        search.WaitForAssertion(() => Assert.Equal(1, _shown));
        Assert.Equal("Add another thing", _graph.Selected?.Commit.Subject);

        await PressAsync(search, "Enter");
        search.WaitForAssertion(() => Assert.Equal(2, _shown));
        Assert.Equal("Add a thing", _graph.Selected?.Commit.Subject);

        await PressAsync(search, "Enter", shift: true);
        search.WaitForAssertion(() => Assert.Equal(3, _shown));
        Assert.Equal("Add another thing", _graph.Selected?.Commit.Subject);

        await PressAsync(search, "Escape");
        Assert.Equal("", _graph.SearchQuery);
        Assert.Empty(search.FindAll("fluent-text-input"));
    }

    [Fact]
    public async Task Find_Toggled_OpensAndClosesTheSearch()
    {
        await _graph.LoadAsync();
        var search = Render<GitGraphSearch>(parameters => parameters.Add(component => component.Graph, _graph));
        var toggle = () => search.Find(".git-graph-find-toggle").ClickAsync(new MouseEventArgs());

        await toggle();
        // Nothing at all inside, so the stylesheet can give it no room.
        Assert.Empty(search.Find(".git-graph-search-status").InnerHtml);
        search.Find("fluent-text-input").Change("thing");
        await PressAsync(search, "Enter");
        search.WaitForAssertion(() => Assert.Contains("1 of 2", search.Markup, StringComparison.Ordinal));

        await toggle();

        Assert.Empty(search.FindAll("fluent-text-input"));
        Assert.Equal("", _graph.SearchQuery);
    }

    private static Task PressAsync(IRenderedComponent<GitGraphSearch> search, string key, bool shift = false) =>
        search.Find("fluent-text-input").KeyDownAsync(new KeyboardEventArgs { Key = key, ShiftKey = shift });

    private sealed class TestAppPaths(string dataDirectory) : IAppPaths
    {
        public string ConfigDirectory => dataDirectory;

        public string DataDirectory => dataDirectory;

        public string CacheDirectory => dataDirectory;

        public string LogDirectory => dataDirectory;
    }
}
