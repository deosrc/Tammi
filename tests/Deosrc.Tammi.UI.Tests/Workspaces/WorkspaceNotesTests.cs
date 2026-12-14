using Bunit;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Workspaces;
using Deosrc.Tammi.UI.Components;
using Deosrc.Tammi.UI.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Deosrc.Tammi.UI.Tests.Workspaces;

public sealed class WorkspaceNotesTests : BunitContext
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tammi-tests", Guid.NewGuid().ToString("N"));
    private readonly WorkspaceTabs _tabs = new();
    private readonly WorkspaceViewState _viewState;
    private readonly WorkspaceStore _store;

    public WorkspaceNotesTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();
        Services.AddScoped<Clipboard>();
        _viewState = new WorkspaceViewState(_tabs);
        _store = new WorkspaceStore(new TestAppPaths(Path.Combine(_root, "data")));
        Services.AddSingleton(_viewState);
        Services.AddSingleton<IWorkspaceStore>(_store);
    }

    private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task Save_SavesTheDraft_AndEndsTheEdit()
    {
        var workspace = await CreateAsync();
        var closed = 0;
        var editor = Edit(workspace, () => closed++);
        var draft = _viewState.GetNotesDraft(workspace.Id)!;
        draft.Summary = "New summary";
        draft.Detail = "New detail";

        await editor.Find("form").SubmitAsync();

        editor.WaitForAssertion(() => Assert.Equal(1, closed));
        var saved = await _store.LoadAsync(workspace.Folder, Token);
        Assert.Equal("New summary", saved.SummaryNote);
        Assert.Equal("New detail", saved.DetailNote);
        Assert.Null(_viewState.GetNotesDraft(workspace.Id));
    }

    [Fact]
    public async Task Save_Failing_KeepsTheDraftAndSaysWhy()
    {
        var workspace = await CreateAsync();
        var editor = Edit(workspace);
        Directory.Delete(workspace.Folder, recursive: true);

        await editor.Find("form").SubmitAsync();

        editor.WaitForAssertion(() => Assert.Contains("Couldn't save the notes.", editor.Markup, StringComparison.Ordinal));
        Assert.NotNull(_viewState.GetNotesDraft(workspace.Id));
    }

    [Fact]
    public async Task Cancel_DropsTheDraft_AndSavesNothing()
    {
        var workspace = await CreateAsync();
        var editor = Edit(workspace);
        _viewState.GetNotesDraft(workspace.Id)!.Summary = "Not saved";

        await editor.FindComponents<FluentButton>().Last().Find("fluent-button").ClickAsync(new());

        Assert.Null(_viewState.GetNotesDraft(workspace.Id));
        Assert.Equal("Old summary", (await _store.LoadAsync(workspace.Folder, Token)).SummaryNote);
    }

    [Fact]
    public async Task ClosingTheTab_DropsTheDraft()
    {
        var workspace = await CreateAsync();
        _tabs.Open(workspace.Id, workspace.Name);
        _viewState.EditNotes(workspace);

        _tabs.Close(workspace.Id);

        Assert.Null(_viewState.GetNotesDraft(workspace.Id));
    }

    private IRenderedComponent<WorkspaceNotesEditor> Edit(Workspace workspace, Action? onClose = null)
    {
        _viewState.EditNotes(workspace);
        return Render<WorkspaceNotesEditor>(p => p
            .Add(c => c.Workspace, workspace)
            .Add(c => c.Draft, _viewState.GetNotesDraft(workspace.Id)!)
            .Add(c => c.OnClose, () => onClose?.Invoke()));
    }

    private Task<Workspace> CreateAsync() => _store.SaveAsync(
        new Workspace
        {
            Id = Workspace.NewId(),
            Name = "Fix login",
            Folder = Path.Combine(_root, "fix-login"),
            SummaryNote = "Old summary",
        },
        Token);

    private sealed class TestAppPaths(string dataDirectory) : IAppPaths
    {
        public string ConfigDirectory => dataDirectory;

        public string DataDirectory => dataDirectory;

        public string CacheDirectory => dataDirectory;

        public string LogDirectory => dataDirectory;
    }
}
