using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Tests.Git;

public sealed class GitDiffOptionsTests
{
    [Theory]
    [InlineData(0, "-U0")]
    [InlineData(5, "-U5")]
    [InlineData(1000, "-U100")]
    public void ToArguments_UsesTheContextLinesInRange(int lines, string expected) =>
        Assert.Equal([expected], new GitDiffOptions(lines).ToArguments());
}
