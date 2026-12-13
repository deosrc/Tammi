using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.Core.Tests.Workspaces;

/// <summary>
/// Remote-only Repositories in the repository step of <see cref="WorkspaceDraft"/>: chosen, then cloned outside the
/// workspace or into it.
/// </summary>
public sealed class WorkspaceDraftRemoteOnlyTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "tammi-draft-remote-tests");

    [Fact]
    public void AddRepository_RemoteOnly_NeedsAChoiceOfWhereToClone()
    {
        var draft = NewDraft();

        var api = draft.AddRepository(RemoteOnly("acme", "api"));

        Assert.NotNull(api);
        Assert.True(api.IsRemoteOnly);
        Assert.Null(api.Repository);
        Assert.Equal("api", api.Name);
        Assert.Equal("api", api.FolderName);
        Assert.Equal("acme", api.Owner);
        Assert.False(api.ClonesIntoWorkspace);
        Assert.NotNull(api.CloneProblem);
        Assert.False(draft.IsRepositoriesValid);
        Assert.Throws<InvalidOperationException>(() => draft.ToCreationRequest());
    }

    [Fact]
    public void AddRepository_RemoteOnlyTwice_IsIgnored()
    {
        var draft = NewDraft();
        var repository = RemoteOnly("acme", "api");
        draft.AddRepository(repository);

        Assert.Null(draft.AddRepository(repository));
        Assert.True(draft.ContainsRepository(repository));
        Assert.Single(draft.Repositories);
    }

    [Fact]
    public void AddRepository_RemoteOnlyWithTheNameOfALocalOne_PrefixesBothOwners()
    {
        var draft = NewDraft();
        var local = draft.AddRepository(Local("acme", "api"))!;

        var remote = draft.AddRepository(RemoteOnly("other", "api"))!;

        Assert.Equal("acme-api", local.FolderName);
        Assert.Equal("other-api", remote.FolderName);
    }

    [Fact]
    public void ClonesIntoWorkspace_RequestsACloneOverSsh()
    {
        var draft = NewDraft();
        draft.BranchName = "fix-login";
        var api = draft.AddRepository(RemoteOnly("acme", "api"))!;

        api.ClonesIntoWorkspace = true;
        api.MergeTarget = "origin/main";

        Assert.Null(api.CloneProblem);
        Assert.Equal(CloneProtocol.Ssh, api.Protocol);
        Assert.Equal("git@github.com:acme/api.git", api.CloneUrl);
        Assert.Equal(new GitRemote("origin", "git@github.com:acme/api.git"), api.Remote);
        Assert.True(draft.IsRepositoriesValid);
        var repository = Assert.Single(draft.ToCreationRequest().Repositories);
        Assert.Equal("git@github.com:acme/api.git", repository.CloneUrl);
        Assert.True(repository.IsClone);
        Assert.Equal("api", repository.FolderName);
        Assert.Equal("origin", repository.Remote);
        Assert.Equal("origin/main", repository.MergeTarget);
    }

    [Fact]
    public void ClonesIntoWorkspace_OverHttps_UsesTheHttpsUrl()
    {
        var draft = NewDraft();
        var api = draft.AddRepository(RemoteOnly("acme", "api"))!;

        api.ClonesIntoWorkspace = true;
        api.Protocol = CloneProtocol.Https;

        Assert.Equal("https://github.com/acme/api.git", api.CloneUrl);
    }

    [Fact]
    public void RemoteOnly_OnlyAnHttpsUrl_DefaultsToHttps()
    {
        var draft = NewDraft();

        var api = draft.AddRepository(new RemoteOnlyRepository(
            [new IntegrationRepository("github", "acme", "api", ["https://github.com/acme/api.git"])]))!;

        Assert.Equal(CloneProtocol.Https, api.Protocol);
    }

    [Fact]
    public void ClonesIntoWorkspace_LocalRepository_StaysFalse()
    {
        var draft = NewDraft();
        var api = draft.AddRepository(Local("acme", "api"))!;

        api.ClonesIntoWorkspace = true;

        Assert.False(api.ClonesIntoWorkspace);
        Assert.Null(api.CloneProblem);
    }

    [Fact]
    public void RemoveRepository_RemoteOnly_RemovesIt()
    {
        var draft = NewDraft();
        var repository = RemoteOnly("acme", "api");
        draft.AddRepository(repository);

        Assert.True(draft.RemoveRepository(repository));

        Assert.Empty(draft.Repositories);
        Assert.False(draft.RemoveRepository(repository));
    }

    [Fact]
    public void ChooseTaskRepositories_NoClone_ChoosesTheRemoteOnlyRepository()
    {
        var draft = NewDraft();
        var task = GitHubTask("acme", "api", 1);
        draft.AddTask(task);
        var remoteOnly = RemoteOnly("acme", "api");

        var added = draft.ChooseTaskRepositories([Local("acme", "web")], [RemoteOnly("acme", "other"), remoteOnly]);

        var chosen = Assert.Single(added);
        Assert.Same(remoteOnly, chosen.RemoteOnlyRepository);
        Assert.Equal([task.Reference], chosen.ChosenForTasks);
        Assert.Equal([chosen], draft.Repositories);
    }

    [Fact]
    public void ChooseTaskRepositories_RemoteOnly_ChosenOnceForTwoTasks()
    {
        var draft = NewDraft();
        draft.AddTask(GitHubTask("acme", "api", 1));
        draft.AddTask(GitHubTask("acme", "api", 2));

        draft.ChooseTaskRepositories([], [RemoteOnly("acme", "api")]);

        var chosen = Assert.Single(draft.Repositories);
        Assert.Equal(2, chosen.ChosenForTasks.Count);
    }

    [Fact]
    public void ChooseTaskRepositories_TaskRemoved_RemovesItsRemoteOnlyRepository()
    {
        var draft = NewDraft();
        var task = GitHubTask("acme", "api", 1);
        draft.AddTask(task);
        draft.ChooseTaskRepositories([], [RemoteOnly("acme", "api")]);

        draft.RemoveTask(task.Reference);
        draft.ChooseTaskRepositories([], [RemoteOnly("acme", "api")]);

        Assert.Empty(draft.Repositories);
    }

    [Fact]
    public void ChooseTaskRepositories_RemovedByTheUser_IsntChosenAgain()
    {
        var draft = NewDraft();
        draft.AddTask(GitHubTask("acme", "api", 1));
        var remoteOnly = RemoteOnly("acme", "api");
        draft.ChooseTaskRepositories([], [remoteOnly]);
        draft.RemoveRepository(remoteOnly);

        Assert.Empty(draft.ChooseTaskRepositories([], [remoteOnly]));
        Assert.Empty(draft.Repositories);
    }

    [Fact]
    public void ReplaceWithClone_KeepsItsPlaceTasksAndChoices()
    {
        var draft = NewDraft();
        var task = GitHubTask("acme", "api", 1);
        draft.AddTask(task);
        draft.ChooseTaskRepositories([], [RemoteOnly("acme", "api")]);
        var remoteOnly = draft.Repositories[0];
        var web = draft.AddRepository(Local("acme", "web"))!;
        remoteOnly.FolderName = "server";
        remoteOnly.BranchName = "own-branch";
        var clone = Local("acme", "api");

        var chosen = draft.ReplaceWithClone(remoteOnly, clone);

        Assert.NotNull(chosen);
        Assert.Same(clone, chosen.Repository);
        Assert.False(chosen.IsRemoteOnly);
        Assert.Equal([chosen, web], draft.Repositories);
        Assert.Equal([task.Reference], chosen.ChosenForTasks);
        Assert.Equal("server", chosen.FolderName);
        Assert.True(chosen.IsFolderNameEdited);
        Assert.Equal("own-branch", chosen.BranchName);
        Assert.True(draft.ContainsRepository(clone));
    }

    [Fact]
    public void ReplaceWithClone_NoLongerChosen_DoesNothing()
    {
        var draft = NewDraft();
        var remoteOnly = draft.AddRepository(RemoteOnly("acme", "api"))!;
        draft.RemoveRepository(remoteOnly);

        Assert.Null(draft.ReplaceWithClone(remoteOnly, Local("acme", "api")));
        Assert.Empty(draft.Repositories);
    }

    [Fact]
    public void ForEditing_ExistingClone_CountsAsInTheWorkspace()
    {
        var workspace = new Workspace
        {
            Id = "id",
            Name = "Fix login",
            Folder = Path.Combine(Root, "Fix login"),
            Repositories =
            [
                new WorkspaceRepository("api", Path.Combine(Root, "Fix login", "api"), "fix-login", "origin/main")
                {
                    CloneUrl = "https://github.com/acme/api.git",
                },
            ],
        };
        var task = GitHubTask("acme", "api", 1);
        var draft = WorkspaceDraft.ForEditing(workspace, []);
        draft.AddTask(task);
        var remoteOnly = RemoteOnly("acme", "api");

        Assert.True(draft.IsExistingRepository(remoteOnly));
        Assert.True(draft.ContainsRepository(remoteOnly));
        Assert.Null(draft.AddRepository(remoteOnly));
        Assert.Empty(draft.ChooseTaskRepositories([], [remoteOnly]));
        Assert.False(draft.IsExistingRepository(RemoteOnly("acme", "web")));
    }

    private static TaskInfo GitHubTask(string owner, string repository, int number) =>
        new("github", $"{owner}/{repository}#{number}", "Issue", new Uri($"https://github.com/{owner}/{repository}/issues/{number}"))
        {
            RepositoryUrl = new Uri($"https://github.com/{owner}/{repository}"),
        };

    private static WorkspaceDraft NewDraft() => new(Root) { FolderName = "Fix login" };

    private static CatalogueRepository Local(string owner, string name) => new()
    {
        Path = Path.Combine(Root, "clones", owner, name),
        Remotes = [new GitRemote("origin", $"git@github.com:{owner}/{name}.git")],
    };

    private static RemoteOnlyRepository RemoteOnly(string owner, string name) => new(
    [
        new IntegrationRepository(
            "github",
            owner,
            name,
            [$"https://github.com/{owner}/{name}.git", $"git@github.com:{owner}/{name}.git"]),
    ]);
}
