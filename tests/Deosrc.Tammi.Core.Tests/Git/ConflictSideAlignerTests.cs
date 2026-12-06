using Deosrc.Tammi.Core.Git;

namespace Deosrc.Tammi.Core.Tests.Git;

public sealed class ConflictSideAlignerTests
{
    private static DiffLine Context(int number, string text) => new(DiffLineKind.Context, text, number, number);

    private static DiffLine Removed(int number, string text) => new(DiffLineKind.Removed, text, number, null);

    private static DiffLine Added(int newNumber, string text) => new(DiffLineKind.Added, text, null, newNumber);

    private static FileDiff Diff(params (string Header, DiffLine[] Lines)[] hunks) =>
        new("f.txt", null, [.. hunks.Select(hunk => new DiffHunk(hunk.Header, hunk.Lines))]);

    [Fact]
    public void Align_ChangesToTheSameLine_ShareARow()
    {
        FileDiff ours = Diff(("@@ -1,3 +1,3 @@", [Context(1, "a"), Removed(2, "b"), Added(2, "ours"), Context(3, "c")]));
        FileDiff theirs = Diff(("@@ -1,3 +1,3 @@", [Context(1, "a"), Removed(2, "b"), Added(2, "theirs"), Context(3, "c")]));

        var rows = ConflictSideAligner.Align(ours, theirs);

        Assert.Equal([1, 2, null, 3], rows.Select(row => row.BaseNumber));
        ConflictRow added = rows[2];
        Assert.Equal("ours", added.Left?.Text);
        Assert.Equal("theirs", added.Right?.Text);
        Assert.Equal(DiffLineKind.Removed, rows[1].Left?.Kind);
        Assert.Equal(DiffLineKind.Removed, rows[1].Right?.Kind);
    }

    [Fact]
    public void Align_ChangesToDifferentLines_AreOnTheirOwnRowsWithTheOtherSideKeepingTheLine()
    {
        FileDiff ours = Diff(("@@ -1,1 +1,0 @@", [Removed(1, "first")]));
        FileDiff theirs = Diff(("@@ -9,1 +9,0 @@", [Removed(9, "ninth")]));

        var rows = ConflictSideAligner.Align(ours, theirs);

        Assert.Equal(3, rows.Count);
        Assert.Equal(DiffLineKind.Removed, rows[0].Left?.Kind);
        Assert.Equal(DiffLineKind.Context, rows[0].Right?.Kind);
        Assert.Equal(7, rows[1].SkippedLines);
        Assert.True(rows[1].IsGap);
        Assert.Equal(DiffLineKind.Context, rows[2].Left?.Kind);
        Assert.Equal(DiffLineKind.Removed, rows[2].Right?.Kind);
    }

    [Fact]
    public void Align_LinesAddedAtTheEnd_FollowTheLastLine()
    {
        FileDiff ours = Diff(("@@ -4,1 +4,2 @@", [Context(4, "d"), Added(5, "ours")]));
        FileDiff theirs = Diff();

        var rows = ConflictSideAligner.Align(ours, theirs);

        Assert.Equal([4, null], rows.Select(row => row.BaseNumber));
        Assert.Equal("ours", rows[1].Left?.Text);
        Assert.Null(rows[1].Right);
    }

    [Fact]
    public void Align_NoChanges_HasNoRows() =>
        Assert.Empty(ConflictSideAligner.Align(Diff(), Diff()));
}
