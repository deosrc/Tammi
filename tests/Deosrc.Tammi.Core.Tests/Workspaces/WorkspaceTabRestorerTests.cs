using Microsoft.Extensions.Time.Testing;
using Deosrc.Tammi.Core.Agents;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Tests.Platform.Pty;
using Deosrc.Tammi.Core.Tests.Settings;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.Core.Tests.Workspaces;

public sealed class WorkspaceTabRestorerTests : IAsyncDisposable
{
    private static readonly AgentDefinition Resumable = new("Resumable", "resumable-agent", "-a")
    {
        SessionIdArguments = ["--id", AgentDefinition.SessionIdPlaceholder],
        ResumeArguments = ["--resume", AgentDefinition.SessionIdPlaceholder],
    };

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("tammi-tests-");
    private readonly RecordingPtyService _pty = new();
    private readonly InMemorySettingsStore _settings = new(new AppSettings
    {
        Agents = new AgentSettings { CustomDefinitions = [Resumable] },
    });

    private readonly Workspace _workspace;

    public WorkspaceTabRestorerTests()
    {
        _workspace = new Workspace
        {
            Id = Workspace.NewId(),
            Name = "one",
            Folder = Path.Combine(_root.FullName, "one"),
            Repositories = [new WorkspaceRepository("api", "/repos/api", "feature", "origin/main")],
        };
        Directory.CreateDirectory(_workspace.MetadataFolder);
    }

    public ValueTask DisposeAsync()
    {
        _root.Delete(recursive: true);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task OpenTabs_AreOpenedAgainByANewRestorer()
    {
        var firstRun = NewRun();
        Assert.Empty((await firstRun.Restorer.RestoreAsync(_workspace)).Problems);
        await firstRun.Agents.StartAsync(_workspace, Resumable);
        firstRun.Graphs.Open(_workspace, _workspace.Repositories[0]);
        await firstRun.Restorer.WhenSavedAsync();
        await firstRun.DisposeAsync();

        var secondRun = NewRun();
        Assert.Empty((await secondRun.Restorer.RestoreAsync(_workspace)).Problems);

        Assert.Single(secondRun.Agents.For(_workspace.Id));
        Assert.Equal("Git: api", Assert.Single(secondRun.Graphs.For(_workspace.Id)).Name);
        await secondRun.DisposeAsync();
    }

    [Fact]
    public async Task MovedTabs_AreOpenedAgainInTheirNewOrder()
    {
        var firstRun = NewRun();
        await firstRun.Restorer.RestoreAsync(_workspace);
        var agent = await firstRun.Agents.StartAsync(_workspace, Resumable);
        var graph = firstRun.Graphs.Open(_workspace, _workspace.Repositories[0]);
        firstRun.Arrangement.Move(_workspace.Id, [agent, graph], ((IMainAreaTab)graph).Id, 0);
        await firstRun.Restorer.WhenSavedAsync();
        await firstRun.DisposeAsync();

        var secondRun = NewRun();
        await secondRun.Restorer.RestoreAsync(_workspace);

        var restoredGraph = Assert.Single(secondRun.Graphs.For(_workspace.Id));
        var restoredAgent = Assert.Single(secondRun.Agents.For(_workspace.Id));
        Assert.True(restoredGraph.StartOrder < restoredAgent.StartOrder);
        await secondRun.DisposeAsync();
    }

    [Fact]
    public async Task RestoreAsync_OnlyTheFirstTimeForAWorkspace()
    {
        var run = NewRun();
        await run.Restorer.RestoreAsync(_workspace);
        await run.Agents.StartAsync(_workspace, Resumable);
        await run.Restorer.WhenSavedAsync();

        await run.Restorer.RestoreAsync(_workspace);

        Assert.Single(run.Agents.For(_workspace.Id));
        await run.DisposeAsync();
    }

    [Fact]
    public async Task ClosedTabs_AreNotOpenedAgain()
    {
        var firstRun = NewRun();
        await firstRun.Restorer.RestoreAsync(_workspace);
        var agent = await firstRun.Agents.StartAsync(_workspace, Resumable);
        var graph = firstRun.Graphs.Open(_workspace, _workspace.Repositories[0]);
        await firstRun.Restorer.WhenSavedAsync();
        await firstRun.Agents.CloseAsync(agent);
        firstRun.Graphs.Close(graph);
        await firstRun.Restorer.WhenSavedAsync();
        await firstRun.DisposeAsync();

        var secondRun = NewRun();
        await secondRun.Restorer.RestoreAsync(_workspace);

        Assert.Empty(secondRun.Agents.For(_workspace.Id));
        Assert.Empty(secondRun.Graphs.For(_workspace.Id));
        await secondRun.DisposeAsync();
    }

    [Fact]
    public async Task RestoreAsync_RepositoryNoLongerInTheWorkspace_ReportsAProblem()
    {
        await new SavedTabsFileStore(Path.Combine(_workspace.MetadataFolder, SavedTabsFileStore.DefaultFileName))
            .SetAsync([new SavedTab(SavedTab.GitGraphKind, Id: "gone")], cancellationToken: TestContext.Current.CancellationToken);
        var run = NewRun();

        var problems = (await run.Restorer.RestoreAsync(_workspace)).Problems;

        Assert.Contains("gone", Assert.Single(problems));
        Assert.Empty(run.Graphs.For(_workspace.Id));
        await run.DisposeAsync();
    }

    [Fact]
    public async Task ActiveTab_IsShownAgain()
    {
        var firstRun = NewRun();
        await firstRun.Restorer.RestoreAsync(_workspace);
        await firstRun.Agents.StartAsync(_workspace, Resumable);
        var graph = firstRun.Graphs.Open(_workspace, _workspace.Repositories[0]);
        firstRun.Restorer.SetActive(_workspace.Id, graph);
        await firstRun.Restorer.WhenSavedAsync();
        await firstRun.DisposeAsync();

        var secondRun = NewRun();
        var restoration = await secondRun.Restorer.RestoreAsync(_workspace);

        Assert.Same(Assert.Single(secondRun.Graphs.For(_workspace.Id)), restoration.Active);
        await secondRun.DisposeAsync();
    }

    [Fact]
    public async Task ActiveTab_Agent_IsShownAgain()
    {
        var firstRun = NewRun();
        await firstRun.Restorer.RestoreAsync(_workspace);
        var agent = await firstRun.Agents.StartAsync(_workspace, Resumable);
        firstRun.Graphs.Open(_workspace, _workspace.Repositories[0]);
        firstRun.Restorer.SetActive(_workspace.Id, agent);
        await firstRun.Restorer.WhenSavedAsync();
        await firstRun.DisposeAsync();

        var secondRun = NewRun();
        var restoration = await secondRun.Restorer.RestoreAsync(_workspace);

        Assert.Same(Assert.Single(secondRun.Agents.For(_workspace.Id)), restoration.Active);
        Assert.Same(restoration.Active, secondRun.Restorer.GetActive(_workspace.Id));
        await secondRun.DisposeAsync();
    }

    [Fact]
    public async Task ActiveTab_DashboardOrClosedTab_IsntRestored()
    {
        var firstRun = NewRun();
        await firstRun.Restorer.RestoreAsync(_workspace);
        var graph = firstRun.Graphs.Open(_workspace, _workspace.Repositories[0]);
        firstRun.Restorer.SetActive(_workspace.Id, graph);
        await firstRun.Restorer.WhenSavedAsync();
        firstRun.Restorer.SetActive(_workspace.Id, null);
        await firstRun.Restorer.WhenSavedAsync();
        await firstRun.DisposeAsync();

        var secondRun = NewRun();
        var restoration = await secondRun.Restorer.RestoreAsync(_workspace);

        Assert.Single(secondRun.Graphs.For(_workspace.Id));
        Assert.Null(restoration.Active);
        await secondRun.DisposeAsync();
    }

    [Fact]
    public async Task WorkspaceTabCloser_CloseAsync_EndsTheAgents_AndOpeningTheTabAgainResumesThem()
    {
        await using var run = NewRun();
        var tabs = new WorkspaceTabs();
        tabs.Open(_workspace.Id, _workspace.Name);
        var closer = new WorkspaceTabCloser(tabs, run.Agents, run.Restorer);
        await run.Restorer.RestoreAsync(_workspace);
        var agent = await run.Agents.StartAsync(_workspace, Resumable);
        Assert.Equal(1, closer.CountRunningAgents(_workspace.Id));

        await closer.CloseAsync(_workspace.Id);

        Assert.Null(tabs.Find(_workspace.Id));
        Assert.Empty(run.Agents.For(_workspace.Id));
        Assert.True(_pty.Sessions[0].Disposed);

        var restoration = await run.Restorer.RestoreAsync(_workspace);

        Assert.True(restoration.Restored);
        Assert.Empty(restoration.Problems);
        var resumed = Assert.Single(run.Agents.For(_workspace.Id));
        Assert.Equal(agent.Agent.SessionId, resumed.Agent.SessionId);
        Assert.False(resumed.HasExited);
    }

    private Run NewRun()
    {
        var agents = new WorkspaceAgents(
            new AgentLauncher(_pty),
            _settings,
            new FakeTimeProvider(new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.Zero)));
        var graphs = new WorkspaceGitGraphs(new GitRepositoryReader(), new GitWorkingTree(new GitCli()), new GitSync(new GitCli()), new GitTags(new GitCli()), new GitBranches(new GitCli()), new GitStash(new GitCli()), new GitDiffs(new GitRepositoryReader(), new GitCli()), _settings);
        var arrangement = new MainAreaTabArrangement();
        return new Run(agents, graphs, arrangement, new WorkspaceTabRestorer(agents, graphs, arrangement: arrangement));
    }

    private sealed record Run(
        WorkspaceAgents Agents,
        WorkspaceGitGraphs Graphs,
        MainAreaTabArrangement Arrangement,
        WorkspaceTabRestorer Restorer)
        : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Agents.DisposeAsync();
            Graphs.Dispose();
            Restorer.Dispose();
        }
    }
}
