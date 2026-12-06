using Deosrc.Tammi.Core.Platform;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Tools;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.Core.Tests.Tools;

public sealed class WorkspaceToolsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly WorkspaceRepository _api = new("api", "/repos/api", "acme", "origin/main");
    private readonly WorkspaceRepository _web = new("web", "/repos/web", "acme", "origin/main");

    public void Dispose() => _folder.Dispose();

    private Workspace Workspace => new()
    {
        Id = "ws",
        Name = "acme",
        Folder = _folder.Path,
        Repositories = [_api, _web],
    };

    private string ApiFolder => Path.Combine(_folder.Path, "api");

    private Workspace SingleRepository => Workspace with { Repositories = [_api] };

    private static ToolDefinition Editor { get; } = new()
    {
        Name = "Editor",
        Executable = "editor",
        Arguments = ["--new", "{LaunchFolder}"],
    };

    private static ToolDefinition SolutionTool { get; } = new()
    {
        Kind = ToolKind.File,
        Name = "IDE",
        MenuLabel = ToolMenuLabel.FileNameWithoutExtension,
        FilePatterns = ["*.sln", "*.slnx"],
        Executable = "ide",
        Arguments = ["{FilePath}"],
    };

    // No predefined tools, so only the custom ones are offered.
    private static ToolSettings Custom(params ToolDefinition[] tools) => new()
    {
        DisabledPredefinedTools = PredefinedTools.All.Select(tool => tool.Id!).ToArray(),
        CustomTools = tools,
    };

    [Fact]
    public void GetEntries_FolderTool_OpensWorkspaceFolder()
    {
        var entry = Assert.Single(External(CreateTools(), Workspace, null, Custom(Editor)));

        Assert.Equal("Editor", entry.Label);
        Assert.Equal(_folder.Path, entry.Path);
        Assert.Null(entry.Repository);
        Assert.Same(Editor, entry.Tool);
        Assert.Equal("/usr/bin/editor", entry.Request!.FileName);
        Assert.Equal(["--new", _folder.Path], entry.Request!.Arguments);
        Assert.Equal(_folder.Path, entry.Request!.WorkingDirectory);
    }

    [Fact]
    public void GetEntries_FolderTool_OpensRepository()
    {
        var tool = Editor with { Arguments = ["{LaunchFolder}", "{RepositoryFolder}", "{WorkspaceFolder}"] };

        var entry = Assert.Single(External(CreateTools(), Workspace, _api, Custom(tool)));

        Assert.Equal(ApiFolder, entry.Path);
        Assert.Same(_api, entry.Repository);
        Assert.Equal([ApiFolder, ApiFolder, _folder.Path], entry.Request!.Arguments);
        Assert.Equal(ApiFolder, entry.Request!.WorkingDirectory);
    }

    [Fact]
    public void GetEntriesForRepository_OpensTheRepository_AndOffersTheTerminal()
    {
        var tool = Editor with { Arguments = ["{LaunchFolder}", "{RepositoryFolder}"] };

        var entries = CreateTools().GetEntriesForRepository(ApiFolder + Path.DirectorySeparatorChar, new ToolSettings { CustomTools = [tool] });

        var entry = Assert.Single(entries, candidate => candidate.Tool == tool);
        Assert.Equal(ApiFolder, entry.Path);
        Assert.Equal([ApiFolder, ApiFolder], entry.Request!.Arguments);
        Assert.Equal(ApiFolder, Assert.Single(entries, candidate => candidate.OpensTerminal).Path);
    }

    [Fact]
    public void GetEntries_LeavesPlaceholdersOutOfTheName()
    {
        var tool = Editor with { Name = "Edit - {LaunchFolder}" };

        Assert.Equal("Edit", Assert.Single(External(CreateTools(), Workspace, _api, Custom(tool))).Label);
    }

    [Fact]
    public void GetEntries_LeavesOutEntriesUsingPlaceholdersWithoutValue()
    {
        var tool = Editor with { Arguments = ["{RepositoryFolder}"] };

        Assert.Empty(External(CreateTools(), Workspace, null, Custom(tool)));
        Assert.Single(External(CreateTools(), Workspace, _api, Custom(tool)));
    }

    [Theory]
    [InlineData(ToolScope.Both, true, true)]
    [InlineData(ToolScope.Workspace, true, false)]
    [InlineData(ToolScope.Repository, false, true)]
    public void GetEntries_FollowsScope(ToolScope scope, bool workspace, bool repository)
    {
        var settings = Custom(Editor with { Scope = scope });

        Assert.Equal(workspace, External(CreateTools(), Workspace, null, settings).Count == 1);
        Assert.Equal(repository, External(CreateTools(), Workspace, _api, settings).Count == 1);
    }

    [Theory]
    [InlineData(ToolScope.Workspace)]
    [InlineData(ToolScope.Repository)]
    public void GetEntries_FileTool_IgnoresScope(ToolScope scope)
    {
        _folder.AddFile(Path.Combine("api", "Api.sln"));
        var settings = Custom(SolutionTool with { Scope = scope });

        Assert.Single(External(CreateTools(), Workspace, null, settings));
        Assert.Single(External(CreateTools(), Workspace, _api, settings));
    }

    [Fact]
    public void GetEntries_LeavesOutDisabledTools()
    {
        Assert.Empty(External(CreateTools(), Workspace, null, Custom(Editor with { Enabled = false })));
    }

    [Fact]
    public void GetEntries_LeavesOutToolsWhoseExecutableIsNotFound()
    {
        var tools = CreateTools(found: name => name == "ide" ? "/usr/bin/ide" : null);

        Assert.Empty(External(tools, Workspace, null, Custom(Editor, Editor with { Executable = " " })));
    }

    [Fact]
    public void GetEntries_ExpandsEnvironmentVariablesInExecutable()
    {
        Environment.SetEnvironmentVariable("TAMMI_TEST_TOOLS", "/opt/tools");
        string? searched = null;
        var tools = CreateTools(found: name =>
        {
            searched = name;
            return name;
        });

        var entry = Assert.Single(External(tools, 
            Workspace, null, Custom(Editor with { Executable = "%TAMMI_TEST_TOOLS%/editor" })));

        Assert.Equal("/opt/tools/editor", searched);
        Assert.Equal("/opt/tools/editor", entry.Request!.FileName);
    }

    [Fact]
    public void GetEntries_OffersToolsInOrder_PredefinedFirst()
    {
        var settings = new ToolSettings { CustomTools = [Editor, Editor with { Name = "Second" }] };

        var labels = CreateTools().GetEntries(Workspace, null, settings).Select(entry => entry.Label).ToArray();

        Assert.Equal(
            [.. PredefinedTools.All.Where(tool => tool.Kind == ToolKind.Folder).Select(tool => tool.Name), "Editor", "Second"],
            labels);
    }

    [Fact]
    public void GetEntries_LeavesOutDisabledPredefinedTools()
    {
        var settings = new ToolSettings().WithEnabled(PredefinedTools.VsCode, false);

        Assert.DoesNotContain(
            PredefinedTools.VsCode.Name,
            External(CreateTools(), Workspace, null, settings).Select(entry => entry.Label));
    }

    [Fact]
    public void GetEntries_FileTool_HasEntryForEachFileInRepository()
    {
        var api = _folder.AddFile(Path.Combine("api", "Api.sln"));
        var tools = _folder.AddFile(Path.Combine("api", "tools", "Tools.slnx"));
        _folder.AddFile(Path.Combine("web", "Web.sln"));

        var entries = External(CreateTools(), Workspace, _api, Custom(SolutionTool));

        Assert.Equal(["IDE", "IDE"], entries.Select(entry => entry.Label));
        Assert.Equal(["Api", "Tools"], entries.Select(entry => entry.MenuLabel));
        Assert.Equal([api, tools], entries.Select(entry => entry.Path));
        Assert.Equal([[api], [tools]], entries.Select(entry => entry.Request!.Arguments));
        Assert.Equal(Path.GetDirectoryName(tools), entries[1].Request!.WorkingDirectory);
        Assert.All(entries, entry => Assert.Same(_api, entry.Repository));
    }

    [Fact]
    public void GetEntries_FileTool_ForWorkspaceFolder_HasFilesOfEveryRepository()
    {
        var api = _folder.AddFile(Path.Combine("api", "Api.sln"));
        var web = _folder.AddFile(Path.Combine("web", "src", "Web.slnx"));

        var entries = External(CreateTools(), Workspace, null, Custom(SolutionTool));

        Assert.Equal([api, web], entries.Select(entry => entry.Path));
        Assert.Equal([_api, _web], entries.Select(entry => entry.Repository));
    }

    [Fact]
    public void GetEntries_FileTool_FillsInFilePlaceholders()
    {
        var file = _folder.AddFile(Path.Combine("api", "src", "Api.sln"));
        var tool = SolutionTool with
        {
            Arguments =
            [
                "{FileDirectory}", "{FileName}", "{FileNameWithoutExtension}", "{FilePath}",
                "{RepositoryFolder}", "{WorkspaceFolder}", "{LaunchFolder}", "{MatchFolder}",
            ],
        };

        var entry = Assert.Single(External(CreateTools(), Workspace, null, Custom(tool)));

        Assert.Equal("IDE", entry.Label);
        Assert.Equal("Api", entry.MenuLabel);
        Assert.Equal(
            [
                Path.GetDirectoryName(file)!, "Api.sln", "Api", file, ApiFolder, _folder.Path, _folder.Path,
                Path.GetDirectoryName(file)!,
            ],
            entry.Request!.Arguments);
    }

    [Theory]
    [InlineData(ToolMenuLabel.FileName, "Api.sln")]
    [InlineData(ToolMenuLabel.FileNameWithoutExtension, "Api")]
    [InlineData(ToolMenuLabel.LaunchFolder, "src")]
    [InlineData(ToolMenuLabel.FullPath, null)]
    public void GetEntries_FileTool_NamesItsMenuItemByTheMenuLabel(ToolMenuLabel label, string? expected)
    {
        var file = _folder.AddFile(Path.Combine("api", "src", "Api.sln"));

        var entry = Assert.Single(External(CreateTools(), Workspace, null, Custom(SolutionTool with { MenuLabel = label })));

        Assert.Equal(expected ?? file, entry.MenuLabel);
    }

    [Fact]
    public void GetEntries_FolderTool_HasNoMenuLabel()
    {
        Assert.Null(Assert.Single(External(CreateTools(), Workspace, null, Custom(Editor))).MenuLabel);
    }

    [Fact]
    public void GetEntries_FileTool_WithoutFiles_HasNoEntries()
    {
        _folder.AddFile(Path.Combine("api", "README.md"));

        Assert.Empty(External(CreateTools(), Workspace, _api, Custom(SolutionTool)));
        Assert.Empty(External(CreateTools(), Workspace, null, Custom(SolutionTool with { FilePatterns = [] })));
    }

    [Fact]
    public void GetEntries_DevContainer_OpensTheFolderOfTheConfigFound()
    {
        var root = _folder.AddFile(Path.Combine("api", ".devcontainer", "devcontainer.json"), "{}");
        var file = _folder.AddFile(Path.Combine("api", "tools", ".devcontainer.json"), "{}");
        var nested = _folder.AddFile(
            Path.Combine("api", "services", "web", ".devcontainer", "devcontainer.json"), "{}");
        var settings = new ToolSettings();

        var entries = External(CreateTools(), Workspace, _api, settings)
            .Where(entry => entry.Tool.Id == PredefinedTools.DevContainer.Id)
            .ToArray();

        Assert.Equal([root, nested, file], entries.Select(entry => entry.Path));
        Assert.Equal(
            [
                ["open", ApiFolder, "--config", root],
                ["open", Path.Combine(ApiFolder, "services", "web"), "--config", nested],
                ["open", Path.Combine(ApiFolder, "tools"), "--config", file],
            ],
            entries.Select(entry => entry.Request!.Arguments));
        Assert.All(entries, entry => Assert.Equal("Dev Container", entry.Label));
        Assert.Equal([Path.GetFileName(ApiFolder), "web", "tools"], entries.Select(entry => entry.MenuLabel));
        Assert.Equal(Path.Combine(ApiFolder, "services", "web"), entries[1].Request!.WorkingDirectory);
        Assert.DoesNotContain(
            External(CreateTools(), Workspace, _web, settings), e => e.Tool.Id == PredefinedTools.DevContainer.Id);
    }

    [Fact]
    public void GroupByTool_DevContainer_LaunchesTheConfigWithoutAsking()
    {
        var config = _folder.AddFile(Path.Combine("web", ".devcontainer.json"), "{}");

        var item = Assert.Single(Group(new ToolSettings()), item => item.Tool.Id == PredefinedTools.DevContainer.Id);

        var launch = Assert.Single(item.Places);
        Assert.Equal(config, launch.Path);
        Assert.Same(launch, item.DefaultEntry);
        Assert.Equal(["open", Path.Combine(_folder.Path, "web"), "--config", config], launch.Request!.Arguments);
    }

    [Fact]
    public void ToolItem_FolderTool_WithSeveralRepositories_HasAPlaceForEachAndNoDefault()
    {
        var editor = Assert.Single(Group(Custom(Editor)), item => item.Tool == Editor);

        Assert.Equal([_folder.Path, ApiFolder, Path.Combine(_folder.Path, "web")], editor.Places.Select(e => e.Path));
        Assert.Null(editor.DefaultEntry);
    }

    [Theory]
    [InlineData(SingleRepositoryTarget.Repository, true)]
    [InlineData(SingleRepositoryTarget.Workspace, false)]
    public void ToolItem_FolderTool_WithOneRepository_DefaultsByTheSetting_AndStillOffersBoth(
        SingleRepositoryTarget target,
        bool opensRepository)
    {
        var settings = Custom(Editor);

        var editor = Assert.Single(GroupSingle(settings, target), item => item.Tool == Editor);

        Assert.Equal([_folder.Path, ApiFolder], editor.Places.Select(e => e.Path));
        Assert.Equal(opensRepository ? ApiFolder : _folder.Path, editor.DefaultEntry!.Path);
        Assert.Equal(opensRepository ? _api : null, editor.DefaultEntry.Repository);
    }

    [Theory]
    [InlineData(SingleRepositoryTarget.Repository, true)]
    [InlineData(SingleRepositoryTarget.Workspace, false)]
    public void ToolItem_Terminal_WithOneRepository_DefaultsByTheSetting(SingleRepositoryTarget target, bool opensRepository)
    {
        var terminal = GroupSingle(Custom(), target).First(item => item.Tool.OpensTerminal);

        Assert.Equal(2, terminal.Places.Count);
        Assert.Equal(opensRepository ? _api : null, terminal.DefaultEntry!.Repository);
        Assert.Equal(opensRepository ? ApiFolder : _folder.Path, terminal.DefaultEntry.Path);
    }

    [Fact]
    public void ToolItem_RepositoryOnlyTool_WithSeveralRepositories_HasNoDefault()
    {
        var editor = Assert.Single(
            Group(Custom(Editor with { Scope = ToolScope.Repository })), item => item.Tool.Name == "Editor");

        Assert.Null(editor.DefaultEntry);
        Assert.Equal(2, editor.Places.Count);
    }

    [Fact]
    public void ToolItem_FileTool_SameCommandAtEachLevel_IsOneLaunch()
    {
        var solution = _folder.AddFile(Path.Combine("api", "Api.sln"));

        var item = Assert.Single(Group(Custom(SolutionTool)), item => item.Tool.Kind == ToolKind.File);

        var launch = Assert.Single(item.Places);
        Assert.Same(launch, item.DefaultEntry);
        Assert.Equal([solution], launch.Request!.Arguments);
    }

    [Fact]
    public void GetEntries_TerminalIsFirst_AndAlwaysOffered()
    {
        var tools = CreateTools(found: _ => null);
        var settings = new ToolSettings
        {
            DisabledPredefinedTools = [PredefinedTools.Terminal.Id!],
            CustomTools = [Editor],
        };

        var workspace = tools.GetEntries(Workspace, null, settings);
        var repository = tools.GetEntries(Workspace, _api, settings);

        var entry = Assert.Single(workspace);
        Assert.True(entry.OpensTerminal);
        Assert.Equal("Terminal", entry.Label);
        Assert.Equal(_folder.Path, entry.Path);
        Assert.Null(entry.Repository);
        Assert.Null(entry.Request);
        Assert.Same(_api, Assert.Single(repository).Repository);
        Assert.Equal(ApiFolder, repository[0].Path);
    }

    [Fact]
    public void GetEntries_TerminalComesBeforeOtherTools()
    {
        var entries = CreateTools().GetEntries(Workspace, null, Custom(Editor));

        Assert.Equal(["Terminal", "Editor"], entries.Select(entry => entry.Label));
    }

    [Fact]
    public void GroupByTool_FolderTool_HasWorkspaceAndEachRepository()
    {
        var items = Group(Custom(Editor));

        var editor = Assert.Single(items, item => item.Tool == Editor);
        Assert.Equal("Editor", editor.Label);
        Assert.Equal(_folder.Path, editor.WorkspaceEntry!.Path);
        Assert.Equal([_api, _web], editor.RepositoryEntries.Select(entry => entry.Repository));
        Assert.Equal([_folder.Path, ApiFolder, Path.Combine(_folder.Path, "web")], editor.Entries.Select(e => e.Path));
    }

    [Fact]
    public void GroupByTool_RepositoryOnlyTool_IsListedWithoutWorkspaceEntry()
    {
        var items = Group(Custom(Editor with { Scope = ToolScope.Repository }));

        var editor = Assert.Single(items, item => item.Tool.Name == "Editor");
        Assert.Null(editor.WorkspaceEntry);
        Assert.Equal("Editor", editor.Label);
        Assert.Equal(2, editor.Entries.Count);
    }

    [Fact]
    public void GroupByTool_WorkspaceOnlyTool_HasNoRepositoryEntries()
    {
        var editor = Assert.Single(
            Group(Custom(Editor with { Scope = ToolScope.Workspace })), item => item.Tool.Name == "Editor");

        Assert.NotNull(editor.WorkspaceEntry);
        Assert.Empty(editor.RepositoryEntries);
    }

    [Fact]
    public void GroupByTool_FileTool_IsOneItemWithAPlaceForEachFile_AndNoDefault()
    {
        var api = _folder.AddFile(Path.Combine("api", "Api.sln"));
        var web = _folder.AddFile(Path.Combine("web", "Web.sln"));

        var item = Assert.Single(Group(Custom(SolutionTool)), item => item.Tool.Kind == ToolKind.File);

        Assert.Equal("IDE", item.Label);
        Assert.Equal([api, web], item.Places.Select(entry => entry.Path));
        Assert.Equal([_api, _web], item.Places.Select(entry => entry.Repository));
        Assert.Null(item.DefaultEntry);
    }

    [Fact]
    public void GroupByTool_FollowsToolOrder_TerminalFirst()
    {
        _folder.AddFile(Path.Combine("api", "Api.sln"));
        var settings = Custom(SolutionTool, Editor);

        var items = Group(settings);

        Assert.Equal(["Terminal", "Editor", "IDE"], items.Select(item => item.Label));
        Assert.True(items[0].Tool.OpensTerminal);
        Assert.Null(items[0].WorkspaceEntry!.Repository);
        Assert.Equal([_api, _web], items[0].RepositoryEntries.Select(entry => entry.Repository));
    }

    [Fact]
    public void GroupByTool_OrdersTerminalThenFileManager_ThenTheOthersAlphabetically()
    {
        var zed = Editor with { Name = "Zed" };
        var alpha = Editor with { Name = "alpha" };
        var files = Editor with { Id = PredefinedTools.FileManager.Id, Name = "Zzz files" };

        var labels = Group(Custom(zed, alpha, files)).Select(item => item.Label).ToList();

        Assert.Equal(["Terminal", "Zzz files", "alpha", "Zed"], labels);
    }

    [Fact]
    public void GroupByTool_RepositoryTools_ComeLast_AlphabeticallyInTheirOwnGroup()
    {
        var settings = Custom(Editor);
        var tools = CreateTools();
        var file = new RepositoryToolsFile([new RepositoryTool("Zap", "z"), new RepositoryTool("Build", "b")], []);
        IReadOnlyList<ToolEntry> api = [.. tools.GetEntries(Workspace, _api, settings), .. tools.GetRepositoryToolEntries(Workspace, _api, file)];

        var items = WorkspaceTools.GroupByTool(settings.Tools, tools.GetEntries(Workspace, null, settings), [api]);

        Assert.Equal(["Terminal", "Editor", "Build (api)", "Zap (api)"], items.Select(item => item.Label));
        Assert.Equal([ToolGroup.Main, ToolGroup.Tammi, ToolGroup.Repository, ToolGroup.Repository], items.Select(item => item.Group));
    }

    [Fact]
    public void GroupByTool_WithoutEntries_IsEmpty()
    {
        Assert.Empty(WorkspaceTools.GroupByTool(new ToolSettings().Tools, [], [[], []]));
    }

    [Fact]
    public void PreferredFolder_AtWorkspaceLevel_IsTheWorkspaceFolder_EvenWithOneRepository()
    {
        var tool = Editor with { Arguments = ["{PreferredFolder}", "{LaunchFolder}"] };

        var entry = Assert.Single(External(CreateTools(), SingleRepository, null, Custom(tool)));

        Assert.Equal([_folder.Path, _folder.Path], entry.Request!.Arguments);
        Assert.Equal(_folder.Path, entry.Path);
        Assert.Null(entry.Repository);
    }

    [Fact]
    public void PreferredFolder_WithSeveralRepositories_IsTheWorkspaceFolder()
    {
        var entry = Assert.Single(External(
            CreateTools(), Workspace, null, Custom(Editor with { Arguments = ["{PreferredFolder}"] })));

        Assert.Equal([_folder.Path], entry.Request!.Arguments);
        Assert.Null(entry.Repository);
    }

    [Fact]
    public void PreferredFolder_ForRepository_IsTheRepository()
    {
        var entry = Assert.Single(External(
            CreateTools(), Workspace, _web, Custom(Editor with { Arguments = ["{PreferredFolder}"] })));

        Assert.Equal([Path.Combine(_folder.Path, "web")], entry.Request!.Arguments);
    }

    [Fact]
    public void PreferredFolder_ToolsThatDoNotUseIt_OpenTheLaunchFolder()
    {
        var entry = Assert.Single(External(CreateTools(), SingleRepository, null, Custom(Editor)));

        Assert.Equal(_folder.Path, entry.Path);
        Assert.Null(entry.Repository);
    }

    [Fact]
    public void PredefinedFolderTools_AtWorkspaceLevel_OpenTheWorkspaceFolder_WhateverTheSetting()
    {
        var entries = External(CreateTools(), SingleRepository, null, new ToolSettings())
            .Where(entry => entry.Tool.Kind == ToolKind.Folder)
            .ToArray();

        Assert.NotEmpty(entries);
        Assert.All(entries, entry => Assert.Equal([_folder.Path], entry.Request!.Arguments));
    }

    [Fact]
    public void Open_Terminal_Throws()
    {
        var entry = new ToolEntry(PredefinedTools.Terminal, "Terminal", "/work", null, null);

        Assert.Throws<InvalidOperationException>(() => CreateTools().Open(entry));
    }

    [Fact]
    public void Open_StartsProcessDetached_WithExecutableFound()
    {
        var launcher = new RecordingProcessLauncher(_ => "/opt/zed/zed");
        var entry = new ToolEntry(Editor, "Zed", "/work", null,
            new ProcessRequest("zed", "/work") { WorkingDirectory = "/work" });

        new WorkspaceTools(launcher).Open(entry);

        var request = Assert.Single(launcher.Detached);
        Assert.Equal("/opt/zed/zed", request.FileName);
        Assert.Equal(["/work"], request.Arguments);
        Assert.Equal("/work", request.WorkingDirectory);
        Assert.False(request.HideWindow);
    }

    [Fact]
    public void Open_WithBatchFileOnWindows_HidesItsWindow()
    {
        var launcher = new RecordingProcessLauncher(_ => @"C:\Toolbox\scripts\rider.cmd");
        var entry = new ToolEntry(Editor, "Rider", @"C:\work", null, new ProcessRequest("rider", @"C:\work"));

        new WorkspaceTools(launcher).Open(entry);

        Assert.Equal(OperatingSystem.IsWindows(), Assert.Single(launcher.Detached).HideWindow);
    }

    [Fact]
    public void Open_WithMissingExecutable_Throws()
    {
        var launcher = new RecordingProcessLauncher(_ => null);
        var entry = new ToolEntry(Editor, "Zed", "/work", null, new ProcessRequest("zed", "/work"));

        Assert.Throws<FileNotFoundException>(() => new WorkspaceTools(launcher).Open(entry));
        Assert.Empty(launcher.Detached);
    }

    [Fact]
    public void GetRepositoryToolEntries_TerminalTool_OpensATerminalThatRunsTheCommand()
    {
        var file = new RepositoryToolsFile([new RepositoryTool("Test", "npm test")], []);

        var entry = Assert.Single(CreateTools().GetRepositoryToolEntries(SingleRepository, _api, file));

        Assert.True(entry.OpensTerminal);
        Assert.Null(entry.Request);
        Assert.Equal("npm test", entry.Command);
        Assert.Equal("Test", entry.Label);
        Assert.Equal(ApiFolder, entry.Path);
        Assert.Same(_api, entry.Repository);
        Assert.Equal("api", entry.Tool.RepositoryFolderName);
        Assert.Equal(ToolScope.Repository, entry.Tool.Scope);
        Assert.Equal(new ToolIconSettings { Source = ToolIconSource.Generic, Generic = ToolIcon.Terminal }, entry.Tool.Icon);
    }

    [Fact]
    public void GetRepositoryToolEntries_ShellTool_RunsTheCommandWithTheShell_InItsWorkingDirectory()
    {
        var file = new RepositoryToolsFile(
            [new RepositoryTool("Docs", "mkdocs serve") { Launch = RepositoryToolLaunch.Shell, WorkingDirectory = "docs/site" }],
            []);

        var entry = Assert.Single(CreateTools().GetRepositoryToolEntries(SingleRepository, _api, file));

        var folder = Path.Combine(ApiFolder, "docs", "site");
        Assert.False(entry.OpensTerminal);
        Assert.Equal(folder, entry.Path);
        Assert.Equal("mkdocs serve", entry.Command);
        Assert.Equal(folder, entry.Request!.WorkingDirectory);
        Assert.Equal("mkdocs serve", entry.Request.Arguments[^1]);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal("/bin/sh", entry.Request.FileName);
            Assert.Equal(["-c", "mkdocs serve"], entry.Request.Arguments);
        }
        else
        {
            Assert.True(entry.Request.HideWindow);
        }

        Assert.Equal(ToolIcon.Application, entry.Tool.Icon.Generic);
    }

    [Fact]
    public void GetRepositoryToolEntries_LeavesOutToolsForOtherPlatforms()
    {
        var other = RepositoryTool.CurrentOperatingSystem == "windows" ? "linux" : "windows";
        var file = new RepositoryToolsFile(
            [
                new RepositoryTool("Here", "make") { OperatingSystems = [RepositoryTool.CurrentOperatingSystem] },
                new RepositoryTool("There", "make") { OperatingSystems = [other] },
            ],
            []);

        Assert.Equal("Here", Assert.Single(CreateTools().GetRepositoryToolEntries(Workspace, _api, file)).Tool.Name);
    }

    [Fact]
    public void GetRepositoryToolEntries_WithSeveralRepositories_AddsTheRepositoryToTheLabel()
    {
        var file = new RepositoryToolsFile([new RepositoryTool("Test", "npm test")], []);

        Assert.Equal("Test (api)", Assert.Single(CreateTools().GetRepositoryToolEntries(Workspace, _api, file)).Label);
    }

    [Fact]
    public void GetEntriesForRepository_WithRepositoryTools_AddsThemAfterTheOthers()
    {
        var file = new RepositoryToolsFile([new RepositoryTool("Test", "npm test")], []);

        var entries = CreateTools().GetEntriesForRepository(ApiFolder, Custom(Editor), file);

        Assert.Equal(["Terminal", "Editor", "Test"], entries.Select(entry => entry.Label));
        Assert.Equal("npm test", entries[^1].Command);
        Assert.Equal(ApiFolder, entries[^1].Path);
    }

    [Fact]
    public void ToolItemHint_ShowsARepositoryToolsCommand()
    {
        var file = new RepositoryToolsFile([new RepositoryTool("Test", "npm test")], []);
        var tools = CreateTools();
        var entries = tools.GetEntriesForRepository(ApiFolder, Custom(Editor), file);

        var items = WorkspaceTools.GroupByTool(Custom(Editor).Tools, [], [entries]);

        Assert.Equal(["Terminal", "Editor", "Test: npm test"], items.Select(item => item.Hint));
    }

    [Fact]
    public void GroupByTool_RepositoryTools_FollowTheOthers_EachRepositorysOwn()
    {
        var settings = Custom(Editor);
        var tools = CreateTools();
        var file = new RepositoryToolsFile([new RepositoryTool("Test", "npm test")], []);
        IReadOnlyList<ToolEntry> api = [.. tools.GetEntries(Workspace, _api, settings), .. tools.GetRepositoryToolEntries(Workspace, _api, file)];
        IReadOnlyList<ToolEntry> web = [.. tools.GetEntries(Workspace, _web, settings), .. tools.GetRepositoryToolEntries(Workspace, _web, file)];

        var items = WorkspaceTools.GroupByTool(settings.Tools, tools.GetEntries(Workspace, null, settings), [api, web]);

        Assert.Equal(["Terminal", "Editor", "Test (api)", "Test (web)"], items.Select(item => item.Label));
        var test = items[2];
        Assert.Null(test.WorkspaceEntry);
        Assert.Same(_api, Assert.Single(test.RepositoryEntries).Repository);
        Assert.Same(test.RepositoryEntries[0], test.DefaultEntry);
    }

    [Fact]
    public void Open_RequestThatHidesItsWindow_KeepsItHidden()
    {
        var launcher = new RecordingProcessLauncher(name => name);
        var entry = new ToolEntry(Editor, "Docs", "/work", null, new ProcessRequest("pwsh", "-Command", "x") { HideWindow = true });

        new WorkspaceTools(launcher).Open(entry);

        Assert.True(Assert.Single(launcher.Detached).HideWindow);
    }

    // Groups the entries of the Workspace Folder and both repositories, as the Tools section lists them.
    private IReadOnlyList<ToolItem> Group(ToolSettings settings)
    {
        var tools = CreateTools();
        return WorkspaceTools.GroupByTool(
            settings.Tools,
            tools.GetEntries(Workspace, null, settings),
            [tools.GetEntries(Workspace, _api, settings), tools.GetEntries(Workspace, _web, settings)]);
    }

    // As Group, for a workspace with only one repository.
    private IReadOnlyList<ToolItem> GroupSingle(ToolSettings settings, SingleRepositoryTarget target)
    {
        var tools = CreateTools();
        return WorkspaceTools.GroupByTool(
            settings.Tools,
            tools.GetEntries(SingleRepository, null, settings),
            [tools.GetEntries(SingleRepository, _api, settings)],
            target);
    }

    // The entries of the tools that start an executable: every entry but the Terminal tool's, which is always there.
    private static IReadOnlyList<ToolEntry> External(
        WorkspaceTools tools,
        Workspace workspace,
        WorkspaceRepository? repository,
        ToolSettings settings) =>
        tools.GetEntries(workspace, repository, settings).Where(entry => !entry.OpensTerminal).ToArray();

    private static WorkspaceTools CreateTools(Func<string, string?>? found = null) =>
        new(new RecordingProcessLauncher(found ?? (name => "/usr/bin/" + name)));

    private sealed class RecordingProcessLauncher(Func<string, string?> found) : IProcessLauncher
    {
        public List<ProcessRequest> Detached { get; } = [];

        public string? FindExecutable(string name) => found(name);

        public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public int Start(ProcessRequest request) => throw new NotSupportedException();

        public void StartDetached(ProcessRequest request) => Detached.Add(request);

        public void Open(string target) => throw new NotSupportedException();
    }
}
