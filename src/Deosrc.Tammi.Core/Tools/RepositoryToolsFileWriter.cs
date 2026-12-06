using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Deosrc.Tammi.Core.Tools;

/// <summary>
/// Adds, changes and removes tools in a repository's <c>.tammi/tools.jsonc</c> (see <see cref="RepositoryToolsFile"/>),
/// creating the file if it doesn't exist.
/// </summary>
/// <remarks>
/// The file is written by people too, so it's changed as little as possible: a new tool is put after the last one in
/// the <c>tools</c> list, indented like it, a changed one is written where it was, and the rest of the file (its
/// comments, layout and line endings) is kept.
/// </remarks>
public static class RepositoryToolsFileWriter
{
    private const string DefaultIndent = "  ";

    private static readonly JsonReaderOptions ReaderOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Adds a tool to a repository's file.
    /// </summary>
    /// <param name="repositoryFolder">The repository's folder (its Workspace Worktree).</param>
    /// <param name="tool">The tool to add.</param>
    /// <returns>The file's full path.</returns>
    /// <exception cref="RepositoryToolsFileException">
    /// The tool can't be added: the file isn't valid, or the tool has a mistake (e.g. it has the name of another tool).
    /// The file is left as it was.
    /// </exception>
    /// <exception cref="IOException">The file couldn't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file couldn't be read or written.</exception>
    public static string Add(string repositoryFolder, RepositoryTool tool)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryFolder);
        ArgumentNullException.ThrowIfNull(tool);

        return Change(repositoryFolder, existing => AddTo(existing, tool));
    }

    /// <summary>
    /// Changes a tool in a repository's file, where it is in the list.
    /// </summary>
    /// <param name="repositoryFolder">The repository's folder (its Workspace Worktree).</param>
    /// <param name="original">The tool as the file has it now.</param>
    /// <param name="tool">What to change it to.</param>
    /// <returns>The file's full path.</returns>
    /// <exception cref="RepositoryToolsFileException">
    /// The tool can't be changed: the file isn't valid, doesn't have the tool as it was (e.g. it's been changed since it
    /// was read), or the changed tool has a mistake. The file is left as it was.
    /// </exception>
    /// <exception cref="IOException">The file couldn't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file couldn't be read or written.</exception>
    public static string Replace(string repositoryFolder, RepositoryTool original, RepositoryTool tool)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryFolder);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(tool);

        return Change(repositoryFolder, existing => ReplaceIn(existing ?? string.Empty, original, tool));
    }

    /// <summary>
    /// Removes a tool from a repository's file, with its line, if it has one of its own.
    /// </summary>
    /// <param name="repositoryFolder">The repository's folder (its Workspace Worktree).</param>
    /// <param name="tool">The tool as the file has it now.</param>
    /// <returns>The file's full path.</returns>
    /// <exception cref="RepositoryToolsFileException">
    /// The tool can't be removed: the file isn't valid, or doesn't have the tool as it was (e.g. it's been changed since
    /// it was read). The file is left as it was.
    /// </exception>
    /// <exception cref="IOException">The file couldn't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file couldn't be read or written.</exception>
    public static string Remove(string repositoryFolder, RepositoryTool tool)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryFolder);
        ArgumentNullException.ThrowIfNull(tool);

        return Change(repositoryFolder, existing => RemoveFrom(existing ?? string.Empty, tool));
    }

    // Reads the file (or null if there's none), changes its contents and writes them back.
    private static string Change(string repositoryFolder, Func<string?, string> change)
    {
        var path = RepositoryToolsFile.PathIn(repositoryFolder);
        var existing = File.Exists(path) ? File.ReadAllText(path) : null;
        var text = change(existing);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Written beside it and then moved over it, so it's never left half written. A byte order mark is kept.
        var bom = existing is not null && File.ReadAllBytes(path) is [0xEF, 0xBB, 0xBF, ..];
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text, new UTF8Encoding(bom));
        File.Move(temporary, path, overwrite: true);
        return path;
    }

    /// <summary>
    /// Adds a tool to the file's contents.
    /// </summary>
    /// <param name="text">The file's contents, or <c>null</c> (or blank) for a new file.</param>
    /// <param name="tool">The tool to add.</param>
    /// <returns>The new contents.</returns>
    /// <exception cref="RepositoryToolsFileException">
    /// The contents aren't valid, or the tool has a mistake (e.g. it has the name of another tool for the same
    /// platforms).
    /// </exception>
    public static string AddTo(string? text, RepositoryTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        var before = string.IsNullOrWhiteSpace(text) ? RepositoryToolsFile.None : RepositoryToolsFile.Parse(text);
        var result = string.IsNullOrWhiteSpace(text) ? NewFile(tool) : Insert(text, tool);
        return Checked(before, result);
    }

    /// <summary>
    /// Changes a tool in the file's contents, where it is in the list.
    /// </summary>
    /// <param name="text">The file's contents.</param>
    /// <param name="original">The tool as the contents have it.</param>
    /// <param name="tool">What to change it to.</param>
    /// <returns>The new contents.</returns>
    /// <exception cref="RepositoryToolsFileException">
    /// The contents aren't valid or don't have the tool, or the changed tool has a mistake.
    /// </exception>
    public static string ReplaceIn(string text, RepositoryTool original, RepositoryTool tool)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(tool);

        var bytes = Encoding.UTF8.GetBytes(text);
        var newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var (start, end) = Find(bytes, original);

        // Written where it was, indented like it. Its first line takes the place of the old one's start.
        var indent = IndentAt(bytes, start);
        var json = ToolJson(tool, indent, newLine)[indent.Length..];
        var result = Encoding.UTF8.GetString(bytes, 0, start) + json + Encoding.UTF8.GetString(bytes, end, bytes.Length - end);
        return Checked(RepositoryToolsFile.Parse(text), result);
    }

    /// <summary>
    /// Removes a tool from the file's contents: the tool and the comma after it, and its line if it's on one of its own
    /// (with a comment after it on that line). The last tool in the list takes the comma before it with it instead.
    /// </summary>
    /// <param name="text">The file's contents.</param>
    /// <param name="tool">The tool as the contents have it.</param>
    /// <returns>The new contents.</returns>
    /// <exception cref="RepositoryToolsFileException">The contents aren't valid or don't have the tool.</exception>
    public static string RemoveFrom(string text, RepositoryTool tool)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(tool);

        var bytes = Encoding.UTF8.GetBytes(text);
        var (start, end) = Find(bytes, tool);

        // The comma after it.
        var after = SkipSpaces(bytes, end);
        var hadComma = after < bytes.Length && bytes[after] == (byte)',';
        if (hadComma)
        {
            end = after + 1;
        }

        var lineStart = start;
        while (lineStart > 0 && bytes[lineStart - 1] is (byte)' ' or (byte)'\t')
        {
            lineStart--;
        }

        if (lineStart == 0 || bytes[lineStart - 1] is (byte)'\n' or (byte)'\r')
        {
            // On a line of its own: the line goes, with a comment after it, if nothing else follows on it.
            var rest = SkipSpaces(bytes, end);
            if (rest + 1 < bytes.Length && bytes[rest] == (byte)'/' && bytes[rest + 1] == (byte)'/')
            {
                while (rest < bytes.Length && bytes[rest] is not ((byte)'\n' or (byte)'\r'))
                {
                    rest++;
                }
            }

            if (rest == bytes.Length || bytes[rest] is (byte)'\n' or (byte)'\r')
            {
                start = lineStart;
                end = rest < bytes.Length && bytes[rest] == (byte)'\r' && rest + 1 < bytes.Length && bytes[rest + 1] == (byte)'\n'
                    ? rest + 2
                    : Math.Min(rest + 1, bytes.Length);
            }
        }
        else
        {
            end = SkipSpaces(bytes, end);
        }

        // The last in the list leaves the comma before it, which goes too if only spaces and line breaks are between.
        var comma = -1;
        if (!hadComma)
        {
            var before = start - 1;
            while (before >= 0 && bytes[before] is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r')
            {
                before--;
            }

            if (before >= 0 && bytes[before] == (byte)',')
            {
                comma = before;
            }
        }

        var result = comma < 0
            ? Encoding.UTF8.GetString(bytes, 0, start)
            : Encoding.UTF8.GetString(bytes, 0, comma) + Encoding.UTF8.GetString(bytes, comma + 1, start - comma - 1);
        result += Encoding.UTF8.GetString(bytes, end, bytes.Length - end);
        return Checked(RepositoryToolsFile.Parse(text), result);
    }

    // The new contents, if they have no problems the old ones didn't: a tool is only written if it would be offered.
    private static string Checked(RepositoryToolsFile before, string result)
    {
        var problems = RepositoryToolsFile.Parse(result).Problems.Except(before.Problems).ToArray();
        if (problems.Length > 0)
        {
            throw new RepositoryToolsFileException(string.Join(" ", problems));
        }

        return result;
    }

    // Where a tool is in the list, as offsets into the UTF-8 bytes: the first item that's the same tool when read.
    private static (int Start, int End) Find(byte[] bytes, RepositoryTool tool)
    {
        foreach (var (start, end) in Read(bytes).Items)
        {
            var item = Encoding.UTF8.GetString(bytes, start, end - start);
            if (RepositoryToolsFile.Parse($"{{\"tools\": [{item}]}}").Tools is [var read] && read.Equals(tool))
            {
                return (start, end);
            }
        }

        throw new RepositoryToolsFileException(
            $"The file doesn't have the tool \"{tool.Name}\" as it was. It may have been changed since it was read.");
    }

    private static int SkipSpaces(byte[] bytes, int index)
    {
        while (index < bytes.Length && bytes[index] is (byte)' ' or (byte)'\t')
        {
            index++;
        }

        return index;
    }

    private static string NewFile(RepositoryTool tool)
    {
        const string newLine = "\n";
        return string.Join(
            newLine,
            "// The tools Tammi offers when this repository is in a workspace.",
            "{",
            $"{DefaultIndent}\"tools\": [",
            ToolJson(tool, DefaultIndent + DefaultIndent, newLine),
            $"{DefaultIndent}]",
            "}",
            string.Empty);
    }

    private static string Insert(string text, RepositoryTool tool)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var layout = Read(bytes);

        string insertion;
        int start;
        int end;
        if (layout.ToolsArrayStart is not { } arrayStart)
        {
            // No list yet: one is put first in the object.
            var indent = layout.FirstPropertyStart is { } first ? IndentAt(bytes, first) : DefaultIndent;
            var list = $"\"tools\": [{newLine}{ToolJson(tool, indent + DefaultIndent, newLine)}{newLine}{indent}]";
            start = layout.RootStart + 1;
            if (layout.FirstPropertyStart is null && IsBlank(bytes, start, layout.RootEnd))
            {
                end = layout.RootEnd;
                insertion = $"{newLine}{indent}{list}{newLine}";
            }
            else
            {
                end = start;
                insertion = $"{newLine}{indent}{list}{(layout.FirstPropertyStart is null ? string.Empty : ",")}";
            }
        }
        else if (layout.Items is [.., var last])
        {
            // After the last tool, indented like it. A trailing comma after it is kept, after the new one.
            var indent = IndentAt(bytes, last.Start);
            start = end = last.End;
            insertion = $",{newLine}{ToolJson(tool, indent, newLine)}";
        }
        else
        {
            // An empty list: the tool goes inside it, indented a step more than the list's property.
            var indent = IndentAt(bytes, layout.ToolsPropertyStart!.Value);
            start = arrayStart + 1;
            if (IsBlank(bytes, start, layout.ToolsArrayEnd!.Value))
            {
                end = layout.ToolsArrayEnd!.Value;
                insertion = $"{newLine}{ToolJson(tool, indent + DefaultIndent, newLine)}{newLine}{indent}";
            }
            else
            {
                // It has comments: they're kept after the tool.
                end = start;
                insertion = $"{newLine}{ToolJson(tool, indent + DefaultIndent, newLine)},";
            }
        }

        return Encoding.UTF8.GetString(bytes, 0, start)
            + insertion
            + Encoding.UTF8.GetString(bytes, end, bytes.Length - end);
    }

    private sealed record Layout(
        int RootStart,
        int RootEnd,
        int? FirstPropertyStart,
        int? ToolsPropertyStart,
        int? ToolsArrayStart,
        int? ToolsArrayEnd,
        IReadOnlyList<(int Start, int End)> Items);

    // Finds where the root object, its "tools" list and the list's items are, as offsets into the UTF-8 bytes.
    private static Layout Read(byte[] bytes)
    {
        var reader = new Utf8JsonReader(bytes, ReaderOptions);
        int? rootStart = null;
        int? rootEnd = null;
        int? firstProperty = null;
        int? toolsProperty = null;
        int? arrayStart = null;
        int? arrayEnd = null;
        var items = new List<(int Start, int End)>();
        var inTools = false;
        try
        {
            while (reader.Read())
            {
                var index = (int)reader.TokenStartIndex;
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject when reader.CurrentDepth == 0:
                        rootStart = index;
                        break;
                    case JsonTokenType.EndObject when reader.CurrentDepth == 0:
                        rootEnd = index;
                        break;
                    case JsonTokenType.PropertyName when reader.CurrentDepth == 1:
                        firstProperty ??= index;
                        if (toolsProperty is null && string.Equals(reader.GetString(), "tools", StringComparison.OrdinalIgnoreCase))
                        {
                            toolsProperty = index;
                            reader.Read();
                            if (reader.TokenType != JsonTokenType.StartArray)
                            {
                                throw new RepositoryToolsFileException(
                                    "The file's \"tools\" isn't a list, so a tool can't be added to it.");
                            }

                            arrayStart = (int)reader.TokenStartIndex;
                            inTools = true;
                        }

                        break;
                    case JsonTokenType.EndArray when inTools && reader.CurrentDepth == 1:
                        arrayEnd = index;
                        inTools = false;
                        break;
                    default:
                        if (inTools && reader.CurrentDepth == 2)
                        {
                            // An item of the list: skip to its end.
                            reader.Skip();
                            items.Add((index, (int)reader.BytesConsumed));
                        }
                        else if (reader.CurrentDepth == 0 && rootStart is null)
                        {
                            throw new RepositoryToolsFileException(
                                "The file isn't an object with a \"tools\" list, so a tool can't be added to it.");
                        }

                        break;
                }
            }
        }
        catch (JsonException ex)
        {
            throw new RepositoryToolsFileException($"The file isn't valid JSON, so a tool can't be added to it. {ex.Message}");
        }

        if (rootStart is null || rootEnd is null)
        {
            throw new RepositoryToolsFileException(
                "The file isn't an object with a \"tools\" list, so a tool can't be added to it.");
        }

        return new Layout(rootStart.Value, rootEnd.Value, firstProperty, toolsProperty, arrayStart, arrayEnd, items);
    }

    // The spaces and tabs before the token at an offset, if it's the first thing on its line; otherwise the line's own
    // indent and a step more.
    private static string IndentAt(byte[] bytes, int index)
    {
        var lineStart = index;
        while (lineStart > 0 && bytes[lineStart - 1] is not (byte)'\n' and not (byte)'\r')
        {
            lineStart--;
        }

        var indentEnd = lineStart;
        while (indentEnd < bytes.Length && bytes[indentEnd] is (byte)' ' or (byte)'\t')
        {
            indentEnd++;
        }

        var indent = Encoding.UTF8.GetString(bytes, lineStart, indentEnd - lineStart);
        return indentEnd == index ? indent : indent + DefaultIndent;
    }

    private static bool IsBlank(byte[] bytes, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (bytes[i] is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                return false;
            }
        }

        return true;
    }

    // The tool as JSON, each line starting with the indent. Settings with their default values are left out.
    private static string ToolJson(RepositoryTool tool, string indent, string newLine)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            NewLine = newLine,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }))
        {
            writer.WriteStartObject();
            writer.WriteString("name", tool.Name);
            writer.WriteString("command", tool.Command);
            if (tool.WorkingDirectory is { } workingDirectory)
            {
                writer.WriteString("workingDirectory", workingDirectory);
            }

            if (tool.Launch != RepositoryToolLaunch.Terminal)
            {
                writer.WriteString("type", tool.Launch.ToString().ToLowerInvariant());
            }

            WriteNames(writer, "os", tool.OperatingSystems);
            WriteNames(writer, "architecture", tool.Architectures);
            writer.WriteEndObject();
        }

        var json = Encoding.UTF8.GetString(stream.ToArray());
        return string.Join(newLine, json.Split(newLine).Select(line => indent + line));
    }

    // One name is written as text, and several as a list.
    private static void WriteNames(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        switch (values)
        {
            case []:
                break;
            case [var only]:
                writer.WriteString(name, only);
                break;
            default:
                writer.WriteStartArray(name);
                foreach (var value in values)
                {
                    writer.WriteStringValue(value);
                }

                writer.WriteEndArray();
                break;
        }
    }
}
