using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Tests.Git;

public sealed class ConflictResolverTests
{
    private static readonly string[] BaseLines = ["a", "b", "c", "d", "e", "f"];

    private static DiffLine Context(int number, string text) => new(DiffLineKind.Context, text, number, number);

    private static DiffLine Removed(int number, string text) => new(DiffLineKind.Removed, text, number, null);

    private static DiffLine Added(int newNumber, string text) => new(DiffLineKind.Added, text, null, newNumber);

    private static FileDiff Diff(string header, params DiffLine[] lines) => new("f.txt", null, [new DiffHunk(header, lines)]);

    // Both sides change line b differently, and only theirs changes line e.
    private static IReadOnlyList<ConflictRow> Rows() => ConflictSideAligner.Align(
        Diff("@@ -1,3 +1,3 @@", Context(1, "a"), Removed(2, "b"), Added(2, "B-ours"), Context(3, "c")),
        new FileDiff("f.txt", null,
        [
            new DiffHunk("@@ -1,3 +1,3 @@", [Context(1, "a"), Removed(2, "b"), Added(2, "B-theirs"), Context(3, "c")]),
            new DiffHunk("@@ -5,1 +5,1 @@", [Removed(5, "e"), Added(5, "E-theirs")]),
        ]));

    [Fact]
    public void Regions_AreTheRunsOfChangedRows()
    {
        var regions = ConflictResolver.Regions(Rows());

        Assert.Equal(2, regions.Count);
        Assert.True(regions[0].IsConflict);
        Assert.Null(regions[0].DefaultChoice);
        Assert.False(regions[1].IsConflict);
        Assert.Equal(ConflictChoice.Theirs, regions[1].DefaultChoice);
    }

    [Theory]
    [InlineData(ConflictChoice.Ours, "a|B-ours|c|d|E-theirs|f")]
    [InlineData(ConflictChoice.Theirs, "a|B-theirs|c|d|E-theirs|f")]
    [InlineData(ConflictChoice.Both, "a|B-ours|B-theirs|c|d|E-theirs|f")]
    [InlineData(ConflictChoice.None, "a|b|c|d|E-theirs|f")]
    public void Resolve_TakesEachRegionFromItsChoice(ConflictChoice first, string expected)
    {
        var choices = new Dictionary<int, ConflictChoice> { [0] = first, [1] = ConflictChoice.Theirs };

        Assert.Equal(expected, string.Join('|', ConflictResolver.Resolve(BaseLines, Rows(), choices)));
    }

    [Fact]
    public void Resolve_NeitherChosenForARegionOnlyOneSideChanged_KeepsTheAncestorsLines()
    {
        var choices = new Dictionary<int, ConflictChoice> { [0] = ConflictChoice.Ours, [1] = ConflictChoice.None };

        Assert.Equal("a|B-ours|c|d|e|f", string.Join('|', ConflictResolver.Resolve(BaseLines, Rows(), choices)));
    }

    [Fact]
    public void Resolve_BothChosenWhereOnlyOneSideChanged_DoesNotRepeatTheAncestorsLines()
    {
        var choices = new Dictionary<int, ConflictChoice> { [0] = ConflictChoice.Ours, [1] = ConflictChoice.Both };

        Assert.Equal("a|B-ours|c|d|E-theirs|f", string.Join('|', ConflictResolver.Resolve(BaseLines, Rows(), choices)));
    }

    [Fact]
    public void Resolve_LinesBothSidesAddedAtTheEnd_CanBeKeptTogether()
    {
        var rows = ConflictSideAligner.Align(
            Diff("@@ -6,1 +6,2 @@", Context(6, "f"), Added(7, "ours")),
            Diff("@@ -6,1 +6,2 @@", Context(6, "f"), Added(7, "theirs")));

        var lines = ConflictResolver.Resolve(BaseLines, rows, new Dictionary<int, ConflictChoice> { [0] = ConflictChoice.Both });

        Assert.Equal("a|b|c|d|e|f|ours|theirs", string.Join('|', lines));
    }

    [Fact]
    public void Resolve_MarkUndecided_WrapsAnUnchosenRegionInConflictMarkers()
    {
        var choices = new Dictionary<int, ConflictChoice> { [1] = ConflictChoice.Theirs };

        var lines = ConflictResolver.Resolve(BaseLines, Rows(), choices, markUndecided: true);

        Assert.Equal("a|<<<<<<< ours|B-ours|=======|B-theirs|>>>>>>> theirs|c|d|E-theirs|f", string.Join('|', lines));
    }

    [Fact]
    public void ResultDiff_ShowsTheChosenChangesAndLeavesOutUnchangedLines()
    {
        var choices = new Dictionary<int, ConflictChoice> { [0] = ConflictChoice.Both, [1] = ConflictChoice.Theirs };

        FileDiff diff = ConflictResolver.ResultDiff("f.txt", BaseLines, Rows(), choices, contextLines: 0);

        Assert.Equal(["@@ -2,1 +2,2 @@", "@@ -5,1 +6,1 @@"], diff.Hunks.Select(hunk => hunk.Header));
        Assert.Equal(
            ["Removed b", "Added B-ours", "Added B-theirs"],
            diff.Hunks[0].Lines.Select(line => $"{line.Kind} {line.Text}"));
        Assert.Equal(["Removed e", "Added E-theirs"], diff.Hunks[1].Lines.Select(line => $"{line.Kind} {line.Text}"));
    }

    [Fact]
    public void ResultDiff_KeepsContextAroundChanges()
    {
        var choices = new Dictionary<int, ConflictChoice> { [0] = ConflictChoice.Ours, [1] = ConflictChoice.None };

        FileDiff diff = ConflictResolver.ResultDiff("f.txt", BaseLines, Rows(), choices, contextLines: 1);

        DiffHunk hunk = Assert.Single(diff.Hunks);
        Assert.Equal(["Context a", "Removed b", "Added B-ours", "Context c"], hunk.Lines.Select(line => $"{line.Kind} {line.Text}"));
    }

    [Fact]
    public void ResultDiff_UndecidedRegion_ShowsConflictMarkersAsAdded()
    {
        var choices = new Dictionary<int, ConflictChoice> { [1] = ConflictChoice.None };

        FileDiff diff = ConflictResolver.ResultDiff("f.txt", BaseLines, Rows(), choices, contextLines: 0);

        Assert.Contains(diff.Hunks[0].Lines, line => line.Kind == DiffLineKind.Added && line.Text == "<<<<<<< ours");
    }

    [Fact]
    public void ResultDiff_NothingChanged_HasNoHunks()
    {
        var choices = new Dictionary<int, ConflictChoice> { [0] = ConflictChoice.None, [1] = ConflictChoice.None };

        Assert.Empty(ConflictResolver.ResultDiff("f.txt", BaseLines, Rows(), choices, contextLines: 3).Hunks);
    }
}
