using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Tests.Git;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.Core.Tests.Workspaces;

public sealed class GitHookTabsTests : IDisposable
{
    private const string WorkspaceId = "repository:/repo";

    private readonly TempRepositories _repos = new();
    private readonly GitHooks _hooks;
    private readonly GitHookTabs _tabs;
    private readonly GitHooksFolder _folder;

    public GitHookTabsTests()
    {
        _hooks = new GitHooks(_repos.Git);
        _tabs = new GitHookTabs(_hooks);
        _folder = new GitHooksFolder(_repos.PathTo("hooks"), null);
    }

    public void Dispose() => _repos.Dispose();

    [Fact]
    public void Open_SameHookTwice_ReturnsTheOpenTab()
    {
        var changes = new List<string>();
        _tabs.Changed += changes.Add;

        var first = _tabs.Open(WorkspaceId, _folder, "pre-commit");
        var second = _tabs.Open(WorkspaceId, _folder, "pre-commit");

        Assert.Same(first, second);
        Assert.Equal("Hook: pre-commit", first.Name);
        Assert.Equal([WorkspaceId], changes);
        Assert.Equal([first], _tabs.For(WorkspaceId));
    }

    [Fact]
    public void Open_UnknownHook_Throws()
    {
        Assert.Throws<ArgumentException>(() => _tabs.Open(WorkspaceId, _folder, "../config"));
    }

    [Fact]
    public void Load_NewHook_StartsWithTheNewScript_AndNeedsSaving()
    {
        var tab = _tabs.Open(WorkspaceId, _folder, "pre-commit");

        _tabs.Load(tab);

        Assert.True(tab.IsLoaded);
        Assert.Null(tab.Hook);
        Assert.Equal(GitHooks.NewScript("pre-commit"), tab.Script);
        Assert.True(tab.HasChanges);
    }

    [Fact]
    public void Load_KeepsTheScriptBeingEdited()
    {
        _hooks.Write(_folder.Path, "pre-commit", "#!/bin/sh\n");
        var tab = _tabs.Open(WorkspaceId, _folder, "pre-commit");
        _tabs.Load(tab);
        Assert.False(tab.HasChanges);

        tab.Script = "#!/bin/sh\nexit 1\n";
        _tabs.Load(tab);

        Assert.Equal("#!/bin/sh\nexit 1\n", tab.Script);
        Assert.True(tab.HasChanges);

        _tabs.Reload(tab);
        Assert.Equal("#!/bin/sh\n", tab.Script);
    }

    [Fact]
    public void Save_WritesTheHook_AndSaysTheFolderChanged()
    {
        var changed = new List<string>();
        _tabs.HooksChanged += changed.Add;
        var tab = _tabs.Open(WorkspaceId, _folder, "pre-commit");
        _tabs.Load(tab);
        tab.Script = "#!/bin/sh\r\nexit 0\r\n";

        _tabs.Save(tab);

        Assert.NotNull(tab.Hook);
        Assert.False(tab.HasChanges);
        Assert.Equal("#!/bin/sh\nexit 0\n", _hooks.Read(_folder.Path, "pre-commit"));
        Assert.Equal([_folder.Path], changed);
    }

    [Fact]
    public void Delete_DeletesTheHook_AndClosesTheTab()
    {
        _hooks.Write(_folder.Path, "pre-commit", "#!/bin/sh\n");
        var tab = _tabs.Open(WorkspaceId, _folder, "pre-commit");
        _tabs.Load(tab);

        _tabs.Delete(tab);

        Assert.Empty(_hooks.List(_folder.Path));
        Assert.Empty(_tabs.For(WorkspaceId));
    }

    [Fact]
    public void CloseAll_ClosesOnlyThatWorkspacesTabs()
    {
        _tabs.Open(WorkspaceId, _folder, "pre-commit");
        _tabs.Open(WorkspaceId, _folder, "pre-push");
        var other = _tabs.Open("repository:/other", _folder, "pre-commit");

        _tabs.CloseAll(WorkspaceId);

        Assert.Empty(_tabs.For(WorkspaceId));
        Assert.Equal([other], _tabs.For("repository:/other"));
    }
}
