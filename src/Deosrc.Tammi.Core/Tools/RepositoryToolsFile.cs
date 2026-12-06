using System.Runtime.InteropServices;
using System.Text.Json;

namespace Deosrc.Tammi.Core.Tools;

/// <summary>
/// The tools a repository defines for itself, read from its <c>.tammi/tools.jsonc</c>, and what was wrong with the
/// file. Repositories don't need one: Tammi works without it.
/// </summary>
/// <remarks>
/// The file is JSON with comments and trailing commas allowed. Its <c>tools</c> list has an object for each tool, with
/// its <c>name</c> and <c>command</c>, and optionally its <c>workingDirectory</c> (relative to the repository's folder),
/// <c>type</c> (<c>terminal</c> or <c>shell</c>, see <see cref="RepositoryToolLaunch"/>), <c>os</c> and <c>architecture</c> (each a name or a list of them).
/// Names are matched ignoring case. A tool with a mistake is left out, and the mistake is listed in
/// <see cref="Problems"/>, so the others are still offered.
/// </remarks>
/// <param name="Tools">The tools, in the file's order, whichever operating system and architecture they're for.</param>
/// <param name="Problems">What's wrong with the file, each as a sentence, in the order found.</param>
public sealed record RepositoryToolsFile(IReadOnlyList<RepositoryTool> Tools, IReadOnlyList<string> Problems)
{
    /// <summary>
    /// The file's path in a repository, as it's shown to the user.
    /// </summary>
    public const string RelativePath = ".tammi/tools.jsonc";

    /// <summary>
    /// The operating systems a tool can be limited to.
    /// </summary>
    public static IReadOnlyList<string> OperatingSystemNames { get; } = ["linux", "macos", "windows"];

    /// <summary>
    /// A repository without the file: no tools, and nothing wrong.
    /// </summary>
    public static RepositoryToolsFile None { get; } = new([], []);

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly string[] KnownSettings = ["name", "command", "workingDirectory", "type", "os", "architecture"];

    /// <summary>
    /// The file's full path in a repository.
    /// </summary>
    /// <param name="repositoryFolder">The repository's folder (its Workspace Worktree).</param>
    public static string PathIn(string repositoryFolder) =>
        Path.Combine(repositoryFolder, ".tammi", "tools.jsonc");

    /// <summary>
    /// Reads a repository's file.
    /// </summary>
    /// <param name="repositoryFolder">The repository's folder (its Workspace Worktree).</param>
    /// <returns>Its tools, or <see cref="None"/> if it has no file.</returns>
    public static RepositoryToolsFile Read(string repositoryFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryFolder);

        string text;
        try
        {
            text = File.ReadAllText(PathIn(repositoryFolder));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return None;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RepositoryToolsFile([], [$"It couldn't be read. {ex.Message}"]);
        }

        return Parse(text);
    }

    /// <summary>
    /// Reads the file's contents.
    /// </summary>
    public static RepositoryToolsFile Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (string.IsNullOrWhiteSpace(text))
        {
            return None;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, DocumentOptions);
        }
        catch (JsonException ex)
        {
            return new RepositoryToolsFile([], [$"It isn't valid JSON. {ex.Message}"]);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || Property(document.RootElement, "tools") is not { ValueKind: JsonValueKind.Array } list)
            {
                return new RepositoryToolsFile([], ["It needs an object with a \"tools\" list."]);
            }

            var tools = new List<RepositoryTool>();
            var problems = new List<string>();
            var index = 0;
            foreach (var element in list.EnumerateArray())
            {
                index++;
                if (ReadTool(element, index, problems) is not { } tool)
                {
                    continue;
                }

                if (tools.Any(other => string.Equals(other.Name, tool.Name, StringComparison.OrdinalIgnoreCase)
                    && Overlap(other.OperatingSystems, tool.OperatingSystems)
                    && Overlap(other.Architectures, tool.Architectures)))
                {
                    problems.Add($"There's more than one tool named \"{tool.Name}\": only the first is offered.");
                    continue;
                }

                tools.Add(tool);
            }

            return new RepositoryToolsFile(tools, problems);
        }
    }

    private static RepositoryTool? ReadTool(JsonElement element, int index, List<string> problems)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            problems.Add($"Tool {index} isn't an object.");
            return null;
        }

        var name = Text(element, "name")?.Trim();
        var label = string.IsNullOrEmpty(name) ? $"Tool {index}" : $"The tool \"{name}\"";
        var count = problems.Count;

        foreach (var property in element.EnumerateObject())
        {
            if (!KnownSettings.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add($"{label} has a setting Tammi doesn't know, \"{property.Name}\", which is ignored.");
                count++;
            }
        }

        if (!IsText(element, "name") || string.IsNullOrEmpty(name))
        {
            problems.Add($"{label} needs a \"name\".");
        }

        var command = Text(element, "command")?.Trim();
        if (!IsText(element, "command") || string.IsNullOrEmpty(command))
        {
            problems.Add($"{label} needs a \"command\".");
        }

        var workingDirectory = ReadWorkingDirectory(element, label, problems);
        var launch = ReadLaunch(element, label, problems);
        var operatingSystems = ReadNames(element, "os", label, problems, OperatingSystemNames);
        var architectures = ReadNames(
            element,
            "architecture",
            label,
            problems,
            Enum.GetNames<Architecture>().Select(architecture => architecture.ToLowerInvariant()).ToArray());

        if (problems.Count > count)
        {
            return null;
        }

        return new RepositoryTool(name!, command!)
        {
            WorkingDirectory = workingDirectory,
            Launch = launch,
            OperatingSystems = operatingSystems,
            Architectures = architectures,
        };
    }

    private static string? ReadWorkingDirectory(JsonElement element, string label, List<string> problems)
    {
        if (Property(element, "workingDirectory") is not { } property || property.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            problems.Add($"{label}'s \"workingDirectory\" needs to be text.");
            return null;
        }

        var problem = CheckWorkingDirectory(property.GetString()!, out var normalized);
        if (problem is not null)
        {
            problems.Add($"{label}'s \"workingDirectory\" {problem}.");
        }

        return normalized;
    }

    /// <summary>
    /// Checks a tool's working directory: it has to be relative to the repository's folder, and stay inside it.
    /// </summary>
    /// <param name="path">The working directory, as written.</param>
    /// <param name="normalized">
    /// The working directory with <c>.</c> and <c>..</c> worked out and <c>/</c> between folders, or <c>null</c> for the
    /// repository's folder or a working directory that isn't allowed.
    /// </param>
    /// <returns>
    /// What's wrong with it, to follow its name (e.g. <c>needs to be inside the repository</c>), or <c>null</c> if it's
    /// allowed.
    /// </returns>
    public static string? CheckWorkingDirectory(string path, out string? normalized)
    {
        ArgumentNullException.ThrowIfNull(path);
        normalized = null;
        path = path.Trim();
        if (Path.IsPathRooted(path) || (path.Length >= 2 && path[1] == ':'))
        {
            return "needs to be relative to the repository's folder";
        }

        // Each ".." has to stay inside the repository.
        var parts = new List<string>();
        foreach (var part in path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..")
            {
                if (parts.Count == 0)
                {
                    return "needs to be inside the repository";
                }

                parts.RemoveAt(parts.Count - 1);
            }
            else if (part != ".")
            {
                parts.Add(part);
            }
        }

        normalized = parts.Count == 0 ? null : string.Join('/', parts);
        return null;
    }

    private static RepositoryToolLaunch ReadLaunch(JsonElement element, string label, List<string> problems)
    {
        if (Property(element, "type") is not { } property || property.ValueKind == JsonValueKind.Null)
        {
            return RepositoryToolLaunch.Terminal;
        }

        var text = property.ValueKind == JsonValueKind.String ? property.GetString()!.Trim() : null;
        foreach (var launch in Enum.GetValues<RepositoryToolLaunch>())
        {
            if (string.Equals(launch.ToString(), text, StringComparison.OrdinalIgnoreCase))
            {
                return launch;
            }
        }

        problems.Add($"{label}'s \"type\" needs to be \"terminal\" or \"shell\".");
        return RepositoryToolLaunch.Terminal;
    }

    private static IReadOnlyList<string> ReadNames(
        JsonElement element,
        string setting,
        string label,
        List<string> problems,
        IReadOnlyList<string> allowed)
    {
        if (Property(element, setting) is not { } property || property.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        IEnumerable<JsonElement> values = property.ValueKind == JsonValueKind.Array
            ? property.EnumerateArray()
            : [property];
        var names = new List<string>();
        foreach (var value in values)
        {
            var name = value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim().ToLowerInvariant() : null;
            if (name is null || !allowed.Contains(name))
            {
                problems.Add($"{label}'s \"{setting}\" needs to be one of {string.Join(", ", allowed.Select(allowedName => $"\"{allowedName}\""))}, or a list of them.");
                return [];
            }

            if (!names.Contains(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    // Two lists of operating systems or architectures share one: empty means all.
    private static bool Overlap(IReadOnlyList<string> first, IReadOnlyList<string> second) =>
        first.Count == 0 || second.Count == 0 || first.Intersect(second).Any();

    private static JsonElement? Property(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static bool IsText(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String };

    private static string? Text(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } property ? property.GetString() : null;

    /// <inheritdoc />
    public bool Equals(RepositoryToolsFile? other) =>
        other is not null && Tools.SequenceEqual(other.Tools) && Problems.SequenceEqual(other.Problems);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Tools.Count, Problems.Count);
}
