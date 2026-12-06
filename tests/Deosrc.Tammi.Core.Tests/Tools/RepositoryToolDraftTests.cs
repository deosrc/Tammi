using Deosrc.Tammi.Core.Tools;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.Core.Tests.Tools;

public sealed class RepositoryToolDraftTests
{
    [Fact]
    public void ToTool_TrimsAndOrders_AndLeavesOutABlankWorkingDirectory()
    {
        var draft = new RepositoryToolDraft { Name = " Test ", Command = " npm test ", WorkingDirectory = "  " };
        draft.OperatingSystems.Add("windows");
        draft.OperatingSystems.Add("Linux");
        draft.Architectures.Add("x64");

        var tool = draft.ToTool();

        Assert.Equal(new RepositoryTool("Test", "npm test") { OperatingSystems = ["linux", "windows"], Architectures = ["x64"] }, tool);
        Assert.Null(tool.WorkingDirectory);
    }

    private static readonly string[] All = ["linux", "macos", "windows"];

    [Fact]
    public void IsTicked_NoneChosen_TicksThemAll()
    {
        var chosen = new HashSet<string>();

        Assert.All(All, name => Assert.True(RepositoryToolDraft.IsTicked(chosen, name)));
    }

    [Fact]
    public void Tick_UntickingOneOfAll_ChoosesTheOthers()
    {
        var chosen = new HashSet<string>();

        RepositoryToolDraft.Tick(chosen, All, "macos", false);

        Assert.Equal(["linux", "windows"], chosen.Order());
        Assert.False(RepositoryToolDraft.IsTicked(chosen, "macos"));
    }

    [Fact]
    public void Tick_UntickingTheLast_TicksThemAllAgain()
    {
        var chosen = new HashSet<string> { "linux" };

        RepositoryToolDraft.Tick(chosen, All, "linux", false);

        Assert.Empty(chosen);
        Assert.All(All, name => Assert.True(RepositoryToolDraft.IsTicked(chosen, name)));
    }

    [Fact]
    public void Tick_TickingTheLastUnticked_ChoosesAll()
    {
        var chosen = new HashSet<string> { "linux", "windows" };

        RepositoryToolDraft.Tick(chosen, All, "macos", true);

        Assert.Empty(chosen);
    }

    [Fact]
    public void Tick_TickingOne_AddsIt()
    {
        var chosen = new HashSet<string> { "linux" };

        RepositoryToolDraft.Tick(chosen, All, "windows", true);

        Assert.Equal(["linux", "windows"], chosen.Order());
    }

    [Fact]
    public void RepositoryToolTabs_OpensOnePerWorkspace_KeepingItsDraft()
    {
        var tabs = new RepositoryToolTabs();
        var changed = new List<string>();
        tabs.Changed += changed.Add;

        var tab = tabs.OpenNew("w1");
        tab.Draft.Name = "Test";

        Assert.Same(tab, tabs.OpenNew("w1"));
        Assert.Equal("Test", tabs.OpenNew("w1").Draft.Name);
        Assert.NotSame(tab, tabs.OpenNew("w2"));
        Assert.Equal("New Repository Tool", tab.Name);
        Assert.Equal(["w1", "w2"], changed);

        tabs.CloseAll("w1");

        Assert.Empty(tabs.For("w1"));
        Assert.Single(tabs.For("w2"));
    }

    [Fact]
    public void RepositoryToolTabs_OpenEdit_FillsTheDraftFromTheTool_OnceForEachTool()
    {
        var tabs = new RepositoryToolTabs();
        var tool = new RepositoryTool("Test", "npm test")
        {
            WorkingDirectory = "web",
            Launch = RepositoryToolLaunch.Shell,
            OperatingSystems = ["linux"],
        };

        var tab = tabs.OpenEdit("w1", "api", tool);

        Assert.True(tab.IsEdit);
        Assert.Equal("Edit Test", tab.Name);
        Assert.Equal("api", tab.Draft.RepositoryFolderName);
        Assert.Equal(tool, tab.Draft.ToTool());
        Assert.Same(tab, tabs.OpenEdit("w1", "api", tool));
        Assert.NotSame(tab, tabs.OpenEdit("w1", "web", tool));
        Assert.NotSame(tab, tabs.OpenNew("w1"));
        Assert.Equal(3, tabs.For("w1").Count);
    }
}
