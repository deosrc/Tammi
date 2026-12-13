using Bunit;
using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;
using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Workspaces;
using Deosrc.Tammi.UI.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace Deosrc.Tammi.UI.Tests.Workspaces;

public sealed class RepositoryPickerTests : BunitContext
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "tammi-picker-tests");

    private readonly FixedCatalogue _catalogue = new(new RepositoryCatalogueSnapshot
    {
        Repositories =
        [
            new CatalogueRepository
            {
                Path = Path.Combine(Root, "clones", "web"),
                Remotes = [new GitRemote("origin", "git@github.com:acme/web.git")],
            },
        ],
        RemoteOnlyRepositories =
        [
            new RemoteOnlyRepository(
            [
                new IntegrationRepository(
                    "github", "acme", "api", ["https://github.com/acme/api.git", "git@github.com:acme/api.git"]),
            ]),
        ],
    });

    public RepositoryPickerTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();
        var git = new GitCli(new GitCliOptions());
        var settings = new MemorySettingsStore();
        Services.AddSingleton<IRepositoryCatalogue>(_catalogue);
        Services.AddSingleton<IGitWorktreeService>(new GitWorktreeService(git, new GitRepositoryReader()));
        Services.AddSingleton<ISettingsStore>(settings);
        Services.AddSingleton(new RepositoryCloner(git, settings, _catalogue));
        Services.AddSingleton<RepositoryPickerClones>();
        Services.AddSingleton<IFolderPicker, NoFolderPicker>();
    }

    [Fact]
    public void ListsRemoteOnlyRepositoriesMarkedAsRemote_EachOnce()
    {
        var picker = Render<RepositoryPicker>(p => p.Add(c => c.Draft, new WorkspaceDraft(Root)));

        var items = picker.WaitForElements(".repository-picker-catalogue li");
        Assert.Equal(2, items.Count);
        Assert.Contains("api", items[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("acme/api", items[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Remote", items[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("web", items[1].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Remote", items[1].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ChosenRemoteOnlyRepository_OffersBothWaysToCloneIt()
    {
        var draft = new WorkspaceDraft(Root);
        draft.AddRepository(_catalogue.Current.RemoteOnlyRepositories[0]);

        var picker = Render<RepositoryPicker>(p => p.Add(c => c.Draft, draft));

        var chosen = picker.WaitForElement(".chosen-repositories");
        Assert.Contains("Clone outside the workspace…", chosen.TextContent, StringComparison.Ordinal);
        Assert.Contains("Clone into the workspace", chosen.TextContent, StringComparison.Ordinal);
        Assert.Empty(picker.FindAll(".chosen-repository-fields"));
    }

    [Fact]
    public void CloneOutsideTheWorkspace_ShowsTheCloneForm()
    {
        var draft = new WorkspaceDraft(Root);
        var chosen = draft.AddRepository(_catalogue.Current.RemoteOnlyRepositories[0])!;
        var picker = Render<RepositoryPicker>(p => p.Add(c => c.Draft, draft));
        picker.WaitForElement(".chosen-repositories");

        picker.InvokeAsync(() => Services.GetRequiredService<RepositoryPickerClones>().For(draft).Start(chosen));

        picker.WaitForAssertion(() =>
            Assert.Contains("Clone acme/api outside the workspace", picker.Find("#clone-heading").TextContent, StringComparison.Ordinal));
        Assert.Empty(picker.FindAll(".repository-picker"));
    }

    private sealed class FixedCatalogue(RepositoryCatalogueSnapshot snapshot) : IRepositoryCatalogue
    {
        public RepositoryCatalogueSnapshot Current { get; } = snapshot;

        public bool IsScanning => false;

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public Task<RepositoryCatalogueSnapshot> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Current);

        public Task<RepositoryCatalogueSnapshot> RescanAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Current);
    }

    private sealed class MemorySettingsStore : ISettingsStore
    {
        public AppSettings Current { get; private set; } = new AppSettings().Normalize();

        public string? LoadProblem => null;

        public event Action? Changed;

        public Task<AppSettings> UpdateAsync(
            Func<AppSettings, AppSettings> update,
            CancellationToken cancellationToken = default)
        {
            Current = update(Current).Normalize();
            Changed?.Invoke();
            return Task.FromResult(Current);
        }
    }

    private sealed class NoFolderPicker : IFolderPicker
    {
        public Task<string?> PickFolderAsync(
            FolderPickerOptions? options = null,
            CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    }
}
