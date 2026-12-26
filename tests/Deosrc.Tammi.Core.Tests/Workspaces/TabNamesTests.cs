using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.Core.Tests.Workspaces;

public class TabNamesTests
{
    [Theory]
    [InlineData("Server", "Server")]
    [InlineData("  API\tserver\n ", "APIserver")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Normalize_TrimsAndRemovesControlCharacters(string? name, string? expected) =>
        Assert.Equal(expected, TabNames.Normalize(name));

    [Fact]
    public void Normalize_CutsALongName_WithoutSplittingASurrogatePair()
    {
        var start = new string('a', TabNames.MaxLength - 1);

        Assert.Equal(start + "b", TabNames.Normalize(start + "bc"));
        Assert.Equal(start, TabNames.Normalize(start + "\ud83d\ude00"));
    }
}
