using System.Globalization;
using System.Text.RegularExpressions;

namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Lines up what each side of a conflicted file changed since the common ancestor, so that changes to the same part of
/// the file are on the same row.
/// </summary>
/// <remarks>
/// Both diffs are from the common ancestor, so the old line numbers of both are lines of the same file. A row is a line
/// of the common ancestor, with what each side did to it (kept it, or removed it). Lines a side added go in rows before
/// the ancestor line they were added in front of, ours and theirs next to each other.
/// </remarks>
public static partial class ConflictSideAligner
{
    [GeneratedRegex(@"^@@ -(\d+)(?:,(\d+))? ")]
    private static partial Regex OldRange();

    /// <summary>
    /// Aligns the two sides' diffs, both from the common ancestor.
    /// </summary>
    public static IReadOnlyList<ConflictRow> Align(FileDiff ours, FileDiff theirs)
    {
        ArgumentNullException.ThrowIfNull(ours);
        ArgumentNullException.ThrowIfNull(theirs);
        Side left = Read(ours);
        Side right = Read(theirs);

        var rows = new List<ConflictRow>();
        int? last = null;
        foreach (int number in left.Lines.Keys.Concat(right.Lines.Keys).Concat(left.Added.Keys).Concat(right.Added.Keys).Distinct().Order())
        {
            if (last is { } previous && number - previous > 1)
            {
                rows.Add(new ConflictRow(null, null, null, number - previous - 1, previous + 1));
            }

            left.Added.TryGetValue(number, out List<DiffLine>? leftAdded);
            right.Added.TryGetValue(number, out List<DiffLine>? rightAdded);
            for (int i = 0; i < Math.Max(leftAdded?.Count ?? 0, rightAdded?.Count ?? 0); i++)
            {
                rows.Add(new ConflictRow(
                    null,
                    leftAdded is not null && i < leftAdded.Count ? leftAdded[i] : null,
                    rightAdded is not null && i < rightAdded.Count ? rightAdded[i] : null,
                    Position: number));
            }

            bool leftHas = left.Lines.TryGetValue(number, out DiffLine? leftLine);
            bool rightHas = right.Lines.TryGetValue(number, out DiffLine? rightLine);
            if (leftHas || rightHas)
            {
                // A side that doesn't show this line kept it, so it has the same text as the other side's version.
                DiffLine shown = (leftLine ?? rightLine)!;
                rows.Add(new ConflictRow(
                    number,
                    leftLine ?? shown with { Kind = DiffLineKind.Context },
                    rightLine ?? shown with { Kind = DiffLineKind.Context },
                    Position: number));
            }

            last = number;
        }

        return NumberRegions(rows);
    }

    /// <summary>
    /// A region is a run of rows where either side added or removed a line. Unchanged rows and gaps end it.
    /// </summary>
    private static List<ConflictRow> NumberRegions(List<ConflictRow> rows)
    {
        int region = -1;
        bool inRegion = false;
        for (int i = 0; i < rows.Count; i++)
        {
            bool changed = !rows[i].IsGap
                && (rows[i].Left?.Kind is DiffLineKind.Added or DiffLineKind.Removed
                    || rows[i].Right?.Kind is DiffLineKind.Added or DiffLineKind.Removed);
            if (changed && !inRegion)
            {
                region++;
            }

            inRegion = changed;
            if (changed)
            {
                rows[i] = rows[i] with { Region = region };
            }
        }

        return rows;
    }

    private sealed class Side
    {
        /// <summary>The lines of the common ancestor that the diff shows, by their number there.</summary>
        public Dictionary<int, DiffLine> Lines { get; } = [];

        /// <summary>The lines added in front of a line of the common ancestor, by that line's number.</summary>
        public Dictionary<int, List<DiffLine>> Added { get; } = [];
    }

    private static Side Read(FileDiff diff)
    {
        var side = new Side();
        foreach (DiffHunk hunk in diff.Hunks)
        {
            // Where the hunk's old lines start: with none (an insertion), the start is the line before the insertion.
            int lastOld = 0;
            if (OldRange().Match(hunk.Header) is { Success: true } match)
            {
                int start = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                bool empty = match.Groups[2].Success && match.Groups[2].Value == "0";
                lastOld = empty ? start : start - 1;
            }

            var pending = new List<DiffLine>();
            void Flush(int before)
            {
                if (pending.Count == 0)
                {
                    return;
                }

                if (!side.Added.TryGetValue(before, out List<DiffLine>? list))
                {
                    side.Added[before] = list = [];
                }

                list.AddRange(pending);
                pending.Clear();
            }

            foreach (DiffLine line in hunk.Lines)
            {
                if (line.Kind == DiffLineKind.Note)
                {
                    continue;
                }

                if (line.OldNumber is not { } old)
                {
                    pending.Add(line);
                    continue;
                }

                Flush(old);
                side.Lines[old] = line;
                lastOld = old;
            }

            Flush(lastOld + 1);
        }

        return side;
    }
}
