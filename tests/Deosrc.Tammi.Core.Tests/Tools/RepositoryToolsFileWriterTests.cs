using Deosrc.Tammi.Core.Tools;

namespace Deosrc.Tammi.Core.Tests.Tools;

public sealed class RepositoryToolsFileWriterTests : IDisposable
{
    private static readonly RepositoryTool Test = new("Test", "npm test");

    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void AddTo_NewFile_HasTheToolInAList()
    {
        var text = RepositoryToolsFileWriter.AddTo(null, Test);

        Assert.Equal(
            """
            // The tools Tammi offers when this repository is in a workspace.
            {
              "tools": [
                {
                  "name": "Test",
                  "command": "npm test"
                }
              ]
            }

            """.ReplaceLineEndings("\n"),
            text);
        Assert.Equal(Test, Assert.Single(RepositoryToolsFile.Parse(text).Tools));
    }

    [Fact]
    public void AddTo_WritesOnlySettingsThatArentDefaults()
    {
        var tool = Test with
        {
            WorkingDirectory = "web",
            Launch = RepositoryToolLaunch.Shell,
            OperatingSystems = ["linux"],
            Architectures = ["x64", "arm64"],
        };

        var text = RepositoryToolsFileWriter.AddTo(null, tool);

        Assert.Contains("\"workingDirectory\": \"web\"", text, StringComparison.Ordinal);
        Assert.Contains("\"type\": \"shell\"", text, StringComparison.Ordinal);
        Assert.Contains("\"os\": \"linux\"", text, StringComparison.Ordinal);
        Assert.Contains("\"architecture\": [", text, StringComparison.Ordinal);
        Assert.Equal(tool, Assert.Single(RepositoryToolsFile.Parse(text).Tools));
    }

    [Fact]
    public void AddTo_WithoutEscapingQuotesOrSymbols()
    {
        var text = RepositoryToolsFileWriter.AddTo(null, Test with { Command = "echo \"a & b\" > out.txt" });

        Assert.Contains("\"command\": \"echo \\\"a & b\\\" > out.txt\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AddTo_ExistingTools_AddsAfterTheLast_KeepingComments()
    {
        const string text = """
            {
                // Build it.
                "tools": [
                    { "name": "Build", "command": "make" }, // the usual way
                ],
            }
            """;

        var result = RepositoryToolsFileWriter.AddTo(text, Test);

        Assert.Equal(
            """
            {
                // Build it.
                "tools": [
                    { "name": "Build", "command": "make" },
                    {
                      "name": "Test",
                      "command": "npm test"
                    }, // the usual way
                ],
            }
            """,
            result);
        Assert.Equal(["Build", "Test"], RepositoryToolsFile.Parse(result).Tools.Select(tool => tool.Name));
    }

    [Fact]
    public void AddTo_KeepsWindowsLineEndings()
    {
        var text = "{\r\n  \"tools\": [\r\n    { \"name\": \"Build\", \"command\": \"make\" }\r\n  ]\r\n}\r\n";

        var result = RepositoryToolsFileWriter.AddTo(text, Test);

        Assert.DoesNotContain("\n", result.Replace("\r\n", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(2, RepositoryToolsFile.Parse(result).Tools.Count);
    }

    [Theory]
    [InlineData("{ \"tools\": [] }")]
    [InlineData("{\n  \"tools\": [\n  ]\n}")]
    [InlineData("{\n  \"tools\": [\n    // none yet\n  ]\n}")]
    [InlineData("{}")]
    [InlineData("{\n}")]
    [InlineData("{\n  \"other\": 1\n}")]
    [InlineData("// Tools\n{\n  // none yet\n}")]
    public void AddTo_EmptyOrNoList_AddsTheTool(string text)
    {
        var result = RepositoryToolsFileWriter.AddTo(text, Test);

        Assert.Equal(Test, Assert.Single(RepositoryToolsFile.Parse(result).Tools));
    }

    [Fact]
    public void AddTo_EmptyListOnItsOwnLines_IsIndentedUnderIt()
    {
        var result = RepositoryToolsFileWriter.AddTo("{\n  \"tools\": [\n  ]\n}\n", Test);

        Assert.Equal("{\n  \"tools\": [\n    {\n      \"name\": \"Test\",\n      \"command\": \"npm test\"\n    }\n  ]\n}\n", result);
    }

    [Theory]
    [InlineData("{ \"tools\": [ ")]
    [InlineData("[]")]
    [InlineData("{ \"tools\": {} }")]
    public void AddTo_InvalidFile_Throws(string text)
    {
        Assert.Throws<RepositoryToolsFileException>(() => RepositoryToolsFileWriter.AddTo(text, Test));
    }

    [Fact]
    public void AddTo_NameOfAnotherTool_ThrowsWithTheProblem()
    {
        var text = RepositoryToolsFileWriter.AddTo(null, Test);

        var exception = Assert.Throws<RepositoryToolsFileException>(() => RepositoryToolsFileWriter.AddTo(text, Test with { Name = "test" }));

        Assert.Equal("There's more than one tool named \"test\": only the first is offered.", exception.Message);
    }

    [Fact]
    public void AddTo_ExistingProblems_DontStopIt()
    {
        const string text = """{ "tools": [ { "name": "Broken" } ] }""";

        var result = RepositoryToolsFileWriter.AddTo(text, Test);

        Assert.Equal(Test, Assert.Single(RepositoryToolsFile.Parse(result).Tools));
    }

    [Fact]
    public void AddTo_ToolWithAMistake_Throws()
    {
        Assert.Throws<RepositoryToolsFileException>(() =>
            RepositoryToolsFileWriter.AddTo(null, Test with { WorkingDirectory = "../outside" }));
    }

    private const string ThreeTools = """
        {
          // Tools for this repository.
          "tools": [
            { "name": "Build", "command": "make" }, // the usual way
            { "name": "Test", "command": "npm test" },
            { "name": "Run", "command": "npm start" }
          ]
        }
        """;

    [Fact]
    public void ReplaceIn_WritesTheToolWhereItWas_KeepingTheRest()
    {
        var result = RepositoryToolsFileWriter.ReplaceIn(ThreeTools, Test, Test with { Command = "npm run test" });

        Assert.Equal(
            """
            {
              // Tools for this repository.
              "tools": [
                { "name": "Build", "command": "make" }, // the usual way
                {
                  "name": "Test",
                  "command": "npm run test"
                },
                { "name": "Run", "command": "npm start" }
              ]
            }
            """,
            result);
    }

    [Fact]
    public void ReplaceIn_RenameToAnotherToolsName_Throws()
    {
        var exception = Assert.Throws<RepositoryToolsFileException>(() =>
            RepositoryToolsFileWriter.ReplaceIn(ThreeTools, Test, Test with { Name = "Build" }));

        Assert.Contains("more than one tool named \"Build\"", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReplaceIn_ToolNotInTheFile_Throws()
    {
        var exception = Assert.Throws<RepositoryToolsFileException>(() =>
            RepositoryToolsFileWriter.ReplaceIn(ThreeTools, Test with { Command = "jest" }, Test));

        Assert.Equal("The file doesn't have the tool \"Test\" as it was. It may have been changed since it was read.", exception.Message);
    }

    [Fact]
    public void RemoveFrom_MiddleTool_TakesItsLine()
    {
        var result = RepositoryToolsFileWriter.RemoveFrom(ThreeTools, Test);

        Assert.Equal(
            """
            {
              // Tools for this repository.
              "tools": [
                { "name": "Build", "command": "make" }, // the usual way
                { "name": "Run", "command": "npm start" }
              ]
            }
            """,
            result);
    }

    [Fact]
    public void RemoveFrom_ToolWithACommentAfterIt_TakesTheComment()
    {
        var result = RepositoryToolsFileWriter.RemoveFrom(ThreeTools, new RepositoryTool("Build", "make"));

        Assert.DoesNotContain("the usual way", result, StringComparison.Ordinal);
        Assert.Equal(["Test", "Run"], RepositoryToolsFile.Parse(result).Tools.Select(tool => tool.Name));
        Assert.Contains("// Tools for this repository.", result, StringComparison.Ordinal);
    }

    [Fact]
    public void RemoveFrom_LastTool_TakesTheCommaBeforeIt()
    {
        var result = RepositoryToolsFileWriter.RemoveFrom(ThreeTools, new RepositoryTool("Run", "npm start"));

        Assert.Contains("{ \"name\": \"Test\", \"command\": \"npm test\" }\n  ]", result.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Equal(["Build", "Test"], RepositoryToolsFile.Parse(result).Tools.Select(tool => tool.Name));
    }

    [Fact]
    public void RemoveFrom_OnlyTool_LeavesAnEmptyList()
    {
        var text = RepositoryToolsFileWriter.AddTo(null, Test);

        var result = RepositoryToolsFileWriter.RemoveFrom(text, Test);

        Assert.Empty(RepositoryToolsFile.Parse(result).Tools);
        Assert.Empty(RepositoryToolsFile.Parse(result).Problems);
        Assert.Contains("\"tools\": [\n  ]", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ \"tools\": [ { \"name\": \"Test\", \"command\": \"npm test\" }, { \"name\": \"Build\", \"command\": \"make\" } ] }", "{ \"tools\": [ { \"name\": \"Build\", \"command\": \"make\" } ] }")]
    [InlineData("{ \"tools\": [ { \"name\": \"Build\", \"command\": \"make\" }, { \"name\": \"Test\", \"command\": \"npm test\" } ] }", "{ \"tools\": [ { \"name\": \"Build\", \"command\": \"make\" } ] }")]
    public void RemoveFrom_ToolsOnOneLine_KeepsTheLine(string text, string expected)
    {
        Assert.Equal(expected, RepositoryToolsFileWriter.RemoveFrom(text, Test));
    }

    [Fact]
    public void RemoveFrom_WindowsLineEndings_TakesTheWholeLine()
    {
        var text = ThreeTools.ReplaceLineEndings("\r\n");

        var result = RepositoryToolsFileWriter.RemoveFrom(text, Test);

        Assert.Equal(RepositoryToolsFileWriter.RemoveFrom(ThreeTools.ReplaceLineEndings("\n"), Test).ReplaceLineEndings("\r\n"), result);
    }

    [Fact]
    public void Replace_And_Remove_ChangeTheFile()
    {
        RepositoryToolsFileWriter.Add(_folder.Path, Test);
        RepositoryToolsFileWriter.Add(_folder.Path, new RepositoryTool("Build", "make"));

        RepositoryToolsFileWriter.Replace(_folder.Path, Test, Test with { Name = "Unit tests" });
        RepositoryToolsFileWriter.Remove(_folder.Path, new RepositoryTool("Build", "make"));

        Assert.Equal(Test with { Name = "Unit tests" }, Assert.Single(RepositoryToolsFile.Read(_folder.Path).Tools));
    }

    [Fact]
    public void Add_CreatesTheFileAndItsFolder()
    {
        var path = RepositoryToolsFileWriter.Add(_folder.Path, Test);

        Assert.Equal(Path.Combine(_folder.Path, ".tammi", "tools.jsonc"), path);
        Assert.Equal(Test, Assert.Single(RepositoryToolsFile.Read(_folder.Path).Tools));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Add_ToExistingFile_KeepsItsTools()
    {
        RepositoryToolsFileWriter.Add(_folder.Path, Test);

        RepositoryToolsFileWriter.Add(_folder.Path, new RepositoryTool("Build", "make"));

        Assert.Equal(["Test", "Build"], RepositoryToolsFile.Read(_folder.Path).Tools.Select(tool => tool.Name));
    }

    [Fact]
    public void Add_KeepsAByteOrderMark()
    {
        var path = _folder.AddFile(".tammi/tools.jsonc");
        File.WriteAllText(path, "{ \"tools\": [] }", new System.Text.UTF8Encoding(true));

        RepositoryToolsFileWriter.Add(_folder.Path, Test);

        Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(path)[..3]);
    }

    [Fact]
    public void Add_InvalidFile_LeavesItAsItWas()
    {
        var path = _folder.AddFile(".tammi/tools.jsonc", "{ oops");

        Assert.Throws<RepositoryToolsFileException>(() => RepositoryToolsFileWriter.Add(_folder.Path, Test));

        Assert.Equal("{ oops", File.ReadAllText(path));
    }
}
