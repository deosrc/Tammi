namespace Deosrc.Tammi.Core.Tools;

/// <summary>
/// A repository tool being written in a repository tool tab (see <see cref="Workspaces.RepositoryToolTab"/>), kept with
/// the tab so switching tabs doesn't lose it.
/// </summary>
public sealed class RepositoryToolDraft
{
    /// <summary>
    /// The folder name of the Workspace Worktree whose file the tool is added to, or <c>null</c> until one is chosen.
    /// </summary>
    public string? RepositoryFolderName { get; set; }

    /// <summary>
    /// The tool's name (see <see cref="RepositoryTool.Name"/>).
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The command it runs (see <see cref="RepositoryTool.Command"/>).
    /// </summary>
    public string Command { get; set; } = string.Empty;

    /// <summary>
    /// The folder it runs in, relative to the repository's folder, or blank for the repository's folder.
    /// </summary>
    public string WorkingDirectory { get; set; } = string.Empty;

    /// <summary>
    /// How it runs its command.
    /// </summary>
    public RepositoryToolLaunch Launch { get; set; } = RepositoryToolLaunch.Terminal;

    /// <summary>
    /// The operating systems it's offered on (see <see cref="RepositoryToolsFile.OperatingSystemNames"/>), or none for
    /// every one.
    /// </summary>
    public ISet<string> OperatingSystems { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The processor architectures it's offered on (e.g. <c>x64</c>), or none for every one.
    /// </summary>
    public ISet<string> Architectures { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A draft of an existing tool, to edit it.
    /// </summary>
    /// <param name="repositoryFolderName">The folder name of the Workspace Worktree whose file has the tool.</param>
    /// <param name="tool">The tool.</param>
    public static RepositoryToolDraft From(string repositoryFolderName, RepositoryTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        var draft = new RepositoryToolDraft
        {
            RepositoryFolderName = repositoryFolderName,
            Name = tool.Name,
            Command = tool.Command,
            WorkingDirectory = tool.WorkingDirectory ?? string.Empty,
            Launch = tool.Launch,
        };
        draft.OperatingSystems.UnionWith(tool.OperatingSystems);
        draft.Architectures.UnionWith(tool.Architectures);
        return draft;
    }

    /// <summary>
    /// Whether a choice of operating system or architecture is shown ticked: when it's chosen, or when none are, as the
    /// tool is then offered on every one.
    /// </summary>
    /// <param name="chosen">The choices made: <see cref="OperatingSystems"/> or <see cref="Architectures"/>.</param>
    /// <param name="name">The choice.</param>
    public static bool IsTicked(ISet<string> chosen, string name)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        return chosen.Count == 0 || chosen.Contains(name);
    }

    /// <summary>
    /// Ticks or unticks a choice of operating system or architecture, keeping at least one ticked, as a tool is always
    /// offered somewhere: unticking the last one ticks them all again. Ticking them all is the same as choosing none, so
    /// the tool is offered on every one, including any the form doesn't list.
    /// </summary>
    /// <param name="chosen">The choices made: <see cref="OperatingSystems"/> or <see cref="Architectures"/>.</param>
    /// <param name="all">Every choice the form shows.</param>
    /// <param name="name">The choice ticked or unticked.</param>
    /// <param name="ticked">Whether it's ticked.</param>
    public static void Tick(ISet<string> chosen, IReadOnlyCollection<string> all, string name, bool ticked)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(all);

        // None chosen means all are ticked.
        if (chosen.Count == 0)
        {
            chosen.UnionWith(all);
        }

        if (ticked)
        {
            chosen.Add(name);
        }
        else
        {
            chosen.Remove(name);
        }

        if (chosen.Count == 0 || all.All(chosen.Contains))
        {
            chosen.Clear();
        }
    }

    /// <summary>
    /// The tool, with its text trimmed, a blank working directory left out and its operating systems and architectures
    /// in a fixed order.
    /// </summary>
    public RepositoryTool ToTool() => new(Name.Trim(), Command.Trim())
    {
        WorkingDirectory = string.IsNullOrWhiteSpace(WorkingDirectory) ? null : WorkingDirectory.Trim(),
        Launch = Launch,
        OperatingSystems = [.. OperatingSystems.Select(name => name.ToLowerInvariant()).Order(StringComparer.Ordinal)],
        Architectures = [.. Architectures.Select(name => name.ToLowerInvariant()).Order(StringComparer.Ordinal)],
    };
}
