namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Builds a conflicted file's resolved text from the common ancestor and a choice for each part that changed.
/// </summary>
public static class ConflictResolver
{
    /// <summary>
    /// The parts of the file that changed, in order, as <see cref="ConflictRow.Region"/> numbers them.
    /// </summary>
    public static IReadOnlyList<ConflictRegion> Regions(IReadOnlyList<ConflictRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var regions = new List<ConflictRegion>();
        foreach (IGrouping<int?, ConflictRow> group in rows.Where(row => row.Region is not null).GroupBy(row => row.Region))
        {
            List<ConflictRow> members = [.. group];
            regions.Add(new ConflictRegion(
                group.Key!.Value,
                [.. members.Where(row => row.BaseNumber is not null).Select(row => (row.Left ?? row.Right)!.Text)],
                [.. members.Where(row => row.Left is { Kind: not DiffLineKind.Removed }).Select(row => row.Left!.Text)],
                [.. members.Where(row => row.Right is { Kind: not DiffLineKind.Removed }).Select(row => row.Right!.Text)]));
        }

        return regions;
    }

    /// <summary>
    /// Writes the resolved file's lines: the common ancestor's, with each region as its choice says.
    /// </summary>
    /// <param name="baseLines">The common ancestor's lines, which fill in what the rows don't show.</param>
    /// <param name="rows">The rows from <see cref="ConflictSideAligner"/>.</param>
    /// <param name="choices">The choice for each region, by <see cref="ConflictRegion.Index"/>.</param>
    /// <param name="markUndecided">
    /// Writes a region with no choice as git's conflict markers around both sides, for a preview. Otherwise it keeps the
    /// common ancestor's lines.
    /// </param>
    public static IReadOnlyList<string> Resolve(
        IReadOnlyList<string> baseLines,
        IReadOnlyList<ConflictRow> rows,
        IReadOnlyDictionary<int, ConflictChoice> choices,
        bool markUndecided = false)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var output = new List<string>();
        Walk(baseLines, rows, output.Add, region => output.AddRange(RegionLines(region, choices, markUndecided)));
        return output;
    }

    /// <summary>
    /// The resolved file as a diff from the common ancestor, with unchanged lines left out but for some around each
    /// change. A region with no choice shows its conflict markers as added lines.
    /// </summary>
    /// <param name="path">The file's path.</param>
    /// <param name="baseLines">The common ancestor's lines.</param>
    /// <param name="rows">The rows from <see cref="ConflictSideAligner"/>.</param>
    /// <param name="choices">The choice for each region that has one, by <see cref="ConflictRegion.Index"/>.</param>
    /// <param name="contextLines">How many unchanged lines to keep around each change.</param>
    public static FileDiff ResultDiff(
        string path,
        IReadOnlyList<string> baseLines,
        IReadOnlyList<ConflictRow> rows,
        IReadOnlyDictionary<int, ConflictChoice> choices,
        int contextLines)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var lines = new List<DiffLine>();
        int old = 1;
        int added = 1;

        void Add(DiffLineKind kind, string text)
        {
            lines.Add(new DiffLine(
                kind,
                text,
                kind == DiffLineKind.Added ? null : old,
                kind == DiffLineKind.Removed ? null : added));
            old += kind == DiffLineKind.Added ? 0 : 1;
            added += kind == DiffLineKind.Removed ? 0 : 1;
        }

        Walk(
            baseLines,
            rows,
            text => Add(DiffLineKind.Context, text),
            region =>
            {
                IReadOnlyList<string> result = RegionLines(region, choices, markUndecided: true);
                if (!choices.ContainsKey(region.Index))
                {
                    region.Base.ToList().ForEach(text => Add(DiffLineKind.Removed, text));
                    result.ToList().ForEach(text => Add(DiffLineKind.Added, text));
                    return;
                }

                foreach ((DiffLineKind kind, string text) in LineDiff(region.Base, result))
                {
                    Add(kind, text);
                }
            });
        return new FileDiff(path, null, Hunks(lines, Math.Max(contextLines, 0)));
    }

    private static IReadOnlyList<string> RegionLines(
        ConflictRegion region, IReadOnlyDictionary<int, ConflictChoice> choices, bool markUndecided) =>
        choices.TryGetValue(region.Index, out ConflictChoice choice)
            ? region.Apply(choice)
            : markUndecided
                ? ["<<<<<<< ours", .. region.Ours, "=======", .. region.Theirs, ">>>>>>> theirs"]
                : region.Base;

    /// <summary>
    /// Goes through the file in order, telling <paramref name="unchanged"/> each line that's not in a region, including
    /// the ones the rows don't show, and <paramref name="changed"/> each region.
    /// </summary>
    private static void Walk(
        IReadOnlyList<string> baseLines,
        IReadOnlyList<ConflictRow> rows,
        Action<string> unchanged,
        Action<ConflictRegion> changed)
    {
        ArgumentNullException.ThrowIfNull(baseLines);
        ArgumentNullException.ThrowIfNull(rows);
        IReadOnlyDictionary<int, ConflictRegion> regions = Regions(rows).ToDictionary(region => region.Index);
        int next = 1;
        int? open = null;

        void CatchUp(int position)
        {
            for (; next < position; next++)
            {
                if (next - 1 < baseLines.Count)
                {
                    unchanged(baseLines[next - 1]);
                }
            }
        }

        void Close()
        {
            if (open is { } index)
            {
                changed(regions[index]);
                open = null;
            }
        }

        foreach (ConflictRow row in rows.Where(row => !row.IsGap))
        {
            if (row.Region != open)
            {
                Close();
            }

            CatchUp(row.Position);
            if (row.Region is { } region)
            {
                open = region;
            }
            else
            {
                unchanged((row.Left ?? row.Right)!.Text);
            }

            if (row.BaseNumber is { } number)
            {
                next = number + 1;
            }
        }

        Close();
        CatchUp(baseLines.Count + 1);
    }

    /// <summary>
    /// The lines kept, removed and added to turn one list into another, by their longest common run. A region is a few
    /// lines, but a very large one is shown as all removed then all added rather than taking long to compare.
    /// </summary>
    private static List<(DiffLineKind Kind, string Text)> LineDiff(IReadOnlyList<string> from, IReadOnlyList<string> to)
    {
        var result = new List<(DiffLineKind, string)>();
        if ((long)from.Count * to.Count > 1_000_000)
        {
            result.AddRange(from.Select(text => (DiffLineKind.Removed, text)));
            result.AddRange(to.Select(text => (DiffLineKind.Added, text)));
            return result;
        }

        var common = new int[from.Count + 1, to.Count + 1];
        for (int i = from.Count - 1; i >= 0; i--)
        {
            for (int j = to.Count - 1; j >= 0; j--)
            {
                common[i, j] = from[i] == to[j] ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
            }
        }

        int a = 0;
        int b = 0;
        while (a < from.Count || b < to.Count)
        {
            if (a < from.Count && b < to.Count && from[a] == to[b])
            {
                result.Add((DiffLineKind.Context, from[a]));
                a++;
                b++;
            }
            else if (a < from.Count && (b == to.Count || common[a + 1, b] >= common[a, b + 1]))
            {
                result.Add((DiffLineKind.Removed, from[a++]));
            }
            else
            {
                result.Add((DiffLineKind.Added, to[b++]));
            }
        }

        return result;
    }

    /// <summary>
    /// Cuts a whole file's lines into hunks of the changed lines with context around them.
    /// </summary>
    private static List<DiffHunk> Hunks(List<DiffLine> lines, int context)
    {
        var keep = new bool[lines.Count];
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Kind != DiffLineKind.Context)
            {
                for (int j = Math.Max(0, i - context); j <= Math.Min(lines.Count - 1, i + context); j++)
                {
                    keep[j] = true;
                }
            }
        }

        var hunks = new List<DiffHunk>();
        int start = 0;
        while (start < lines.Count)
        {
            if (!keep[start])
            {
                start++;
                continue;
            }

            int end = start;
            while (end + 1 < lines.Count && keep[end + 1])
            {
                end++;
            }

            List<DiffLine> hunk = lines.GetRange(start, end - start + 1);
            int oldCount = hunk.Count(line => line.OldNumber is not null);
            int newCount = hunk.Count(line => line.NewNumber is not null);
            int oldStart = hunk.FirstOrDefault(line => line.OldNumber is not null)?.OldNumber
                ?? lines.Take(start).Count(line => line.OldNumber is not null) + 1;
            int newStart = hunk.FirstOrDefault(line => line.NewNumber is not null)?.NewNumber
                ?? lines.Take(start).Count(line => line.NewNumber is not null) + 1;
            hunks.Add(new DiffHunk($"@@ -{oldStart},{oldCount} +{newStart},{newCount} @@", hunk));
            start = end + 1;
        }

        return hunks;
    }
}
