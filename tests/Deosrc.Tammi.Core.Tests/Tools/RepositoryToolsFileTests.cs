using System.Runtime.InteropServices;
using Deosrc.Tammi.Core.Tools;

namespace Deosrc.Tammi.Core.Tests.Tools;

public sealed class RepositoryToolsFileTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Read_WithoutFile_HasNoToolsOrProblems()
    {
        Assert.Same(RepositoryToolsFile.None, RepositoryToolsFile.Read(_folder.Path));
    }

    [Fact]
    public void Read_ReadsTheFileInTheTammiFolder()
    {
        _folder.AddFile(".tammi/tools.jsonc", """{ "tools": [ { "name": "Build", "command": "make" } ] }""");

        var file = RepositoryToolsFile.Read(_folder.Path);

        Assert.Equal(new RepositoryTool("Build", "make"), Assert.Single(file.Tools));
        Assert.Empty(file.Problems);
    }

    [Fact]
    public void Parse_ReadsEverySetting_WithCommentsAndTrailingCommas()
    {
        var file = RepositoryToolsFile.Parse("""
            {
              // Tools for this repository.
              "tools": [
                {
                  "name": "Run the API",
                  "command": "dotnet run",
                  "workingDirectory": "src/Api/",
                  "launch": "shell",
                  "os": ["Linux", "windows"],
                  "architecture": "X64", /* one name or a list */
                },
              ],
            }
            """);

        var tool = Assert.Single(file.Tools);
        Assert.Empty(file.Problems);
        Assert.Equal("Run the API", tool.Name);
        Assert.Equal("dotnet run", tool.Command);
        Assert.Equal("src/Api", tool.WorkingDirectory);
        Assert.Equal(RepositoryToolLaunch.Shell, tool.Launch);
        Assert.Equal(["linux", "windows"], tool.OperatingSystems);
        Assert.Equal(["x64"], tool.Architectures);
    }

    [Fact]
    public void Parse_OptionalSettings_HaveDefaults()
    {
        var tool = Assert.Single(RepositoryToolsFile.Parse("""{ "tools": [ { "name": "Test", "command": "npm test" } ] }""").Tools);

        Assert.Null(tool.WorkingDirectory);
        Assert.Equal(RepositoryToolLaunch.Terminal, tool.Launch);
        Assert.Empty(tool.OperatingSystems);
        Assert.Empty(tool.Architectures);
    }

    [Fact]
    public void Parse_MatchesSettingNamesIgnoringCase()
    {
        var tool = Assert.Single(RepositoryToolsFile.Parse(
            """{ "Tools": [ { "NAME": "Test", "Command": "npm test", "launch": "Terminal" } ] }""").Tools);

        Assert.Equal("Test", tool.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_Empty_HasNoToolsOrProblems(string text)
    {
        Assert.Same(RepositoryToolsFile.None, RepositoryToolsFile.Parse(text));
    }

    [Theory]
    [InlineData("{ \"tools\": [ ")]
    [InlineData("[]")]
    [InlineData("{ \"tools\": {} }")]
    [InlineData("{}")]
    public void Parse_WrongShape_SaysSo(string text)
    {
        var file = RepositoryToolsFile.Parse(text);

        Assert.Empty(file.Tools);
        Assert.Single(file.Problems);
    }

    [Fact]
    public void Parse_LeavesOutToolsWithMistakes_AndKeepsTheOthers()
    {
        var file = RepositoryToolsFile.Parse("""
            {
              "tools": [
                { "command": "make" },
                { "name": "No command" },
                { "name": "Good", "command": "make" },
                { "name": "Bad launch", "command": "make", "launch": "window" },
                { "name": "Bad OS", "command": "make", "os": "beos" },
                { "name": "Bad architecture", "command": "make", "architecture": ["x64", "z80"] },
                { "name": "Outside", "command": "make", "workingDirectory": "src/../.." },
                { "name": "Absolute", "command": "make", "workingDirectory": "/etc" },
                "not a tool",
              ]
            }
            """);

        Assert.Equal("Good", Assert.Single(file.Tools).Name);
        Assert.Equal(
            [
                "Tool 1 needs a \"name\".",
                "The tool \"No command\" needs a \"command\".",
                "The tool \"Bad launch\"'s \"launch\" needs to be \"terminal\" or \"shell\".",
            ],
            file.Problems.Take(3));
        Assert.Contains("The tool \"Bad OS\"'s \"os\" needs to be one of \"linux\", \"macos\", \"windows\", or a list of them.", file.Problems);
        Assert.Contains(file.Problems, problem => problem.StartsWith("The tool \"Bad architecture\"'s \"architecture\"", StringComparison.Ordinal));
        Assert.Contains("The tool \"Outside\"'s \"workingDirectory\" needs to be inside the repository.", file.Problems);
        Assert.Contains("The tool \"Absolute\"'s \"workingDirectory\" needs to be relative to the repository's folder.", file.Problems);
        Assert.Equal("Tool 9 isn't an object.", file.Problems[^1]);
    }

    [Fact]
    public void Parse_UnknownSetting_IsReported_ButTheToolIsKept()
    {
        var file = RepositoryToolsFile.Parse("""{ "tools": [ { "name": "Run", "command": "go run .", "cwd": "cmd" } ] }""");

        Assert.Single(file.Tools);
        Assert.Equal("The tool \"Run\" has a setting Tammi doesn't know, \"cwd\", which is ignored.", Assert.Single(file.Problems));
    }

    [Theory]
    [InlineData(".", null)]
    [InlineData("./", null)]
    [InlineData("src/..", null)]
    [InlineData("src/./api/../web", "src/web")]
    [InlineData("src\\web", "src/web")]
    public void Parse_WorkingDirectory_IsTidied(string path, string? expected)
    {
        var file = RepositoryToolsFile.Parse(
            $$"""{ "tools": [ { "name": "Run", "command": "make", "workingDirectory": "{{path.Replace("\\", "\\\\")}}" } ] }""");

        Assert.Equal(expected, Assert.Single(file.Tools).WorkingDirectory);
    }

    [Theory]
    [InlineData("src/Api", null, "src/Api")]
    [InlineData("", null, null)]
    [InlineData("../web", "needs to be inside the repository", null)]
    [InlineData("/etc", "needs to be relative to the repository's folder", null)]
    [InlineData("C:\\work", "needs to be relative to the repository's folder", null)]
    public void CheckWorkingDirectory_SaysWhatsWrong(string path, string? problem, string? normalized)
    {
        Assert.Equal(problem, RepositoryToolsFile.CheckWorkingDirectory(path, out var result));
        Assert.Equal(normalized, result);
    }

    [Fact]
    public void Parse_SameNameForDifferentPlatforms_IsAllowed()
    {
        var file = RepositoryToolsFile.Parse("""
            {
              "tools": [
                { "name": "Build", "command": "./build.sh", "os": "linux" },
                { "name": "Build", "command": ".\\build.ps1", "os": "windows" },
                { "name": "build", "command": "make" },
              ]
            }
            """);

        Assert.Equal(["./build.sh", ".\\build.ps1"], file.Tools.Select(tool => tool.Command));
        Assert.Equal("There's more than one tool named \"build\": only the first is offered.", Assert.Single(file.Problems));
    }

    [Fact]
    public void Equals_ComparesTheToolsAndProblems()
    {
        const string text = """{ "tools": [ { "name": "Build", "command": "make", "os": ["linux"] }, { "name": "" } ] }""";

        Assert.Equal(RepositoryToolsFile.Parse(text), RepositoryToolsFile.Parse(text));
        Assert.NotEqual(RepositoryToolsFile.Parse(text), RepositoryToolsFile.Parse(text.Replace("make", "make all")));
    }

    [Theory]
    [InlineData(new string[0], new string[0], "linux", Architecture.X64, true)]
    [InlineData(new[] { "windows" }, new string[0], "linux", Architecture.X64, false)]
    [InlineData(new[] { "windows", "linux" }, new string[0], "linux", Architecture.X64, true)]
    [InlineData(new string[0], new[] { "arm64" }, "linux", Architecture.X64, false)]
    [InlineData(new[] { "linux" }, new[] { "x64", "arm64" }, "linux", Architecture.Arm64, true)]
    public void IsOfferedOn_FollowsTheOperatingSystemsAndArchitectures(
        string[] operatingSystems,
        string[] architectures,
        string operatingSystem,
        Architecture architecture,
        bool offered)
    {
        var tool = new RepositoryTool("Build", "make")
        {
            OperatingSystems = operatingSystems,
            Architectures = architectures,
        };

        Assert.Equal(offered, tool.IsOfferedOn(operatingSystem, architecture));
    }
}
