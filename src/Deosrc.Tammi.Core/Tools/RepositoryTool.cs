using System.Runtime.InteropServices;

namespace Deosrc.Tammi.Core.Tools;

/// <summary>
/// A tool a repository defines for itself, in its <c>.tammi/tools.jsonc</c> (see <see cref="RepositoryToolsFile"/>):
/// a command, e.g. to build or run it, offered in the Workspace View when the repository is in the workspace.
/// </summary>
/// <param name="Name">What the tool is called in the Tools section.</param>
/// <param name="Command">The command it runs, as typed into a shell.</param>
public sealed record RepositoryTool(string Name, string Command)
{
    /// <summary>
    /// The folder the command runs in, relative to the repository's folder, or <c>null</c> for the repository's folder.
    /// It's always inside the repository.
    /// </summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// How the command runs: in a terminal tab (the default), or in the background by the platform's shell.
    /// </summary>
    public RepositoryToolLaunch Launch { get; init; } = RepositoryToolLaunch.Terminal;

    /// <summary>
    /// The operating systems the tool is offered on (<see cref="RepositoryToolsFile.OperatingSystemNames"/>), in lower
    /// case, or none for every one.
    /// </summary>
    public IReadOnlyList<string> OperatingSystems { get; init; } = [];

    /// <summary>
    /// The processor architectures the tool is offered on, as <see cref="Architecture"/> names in lower case (e.g.
    /// <c>x64</c> or <c>arm64</c>), or none for every one.
    /// </summary>
    public IReadOnlyList<string> Architectures { get; init; } = [];

    /// <summary>
    /// Whether the tool is offered on an operating system and architecture.
    /// </summary>
    /// <param name="operatingSystem">The operating system, e.g. <c>linux</c>.</param>
    /// <param name="architecture">The processor architecture.</param>
    public bool IsOfferedOn(string operatingSystem, Architecture architecture) =>
        (OperatingSystems.Count == 0 || OperatingSystems.Contains(operatingSystem, StringComparer.OrdinalIgnoreCase))
        && (Architectures.Count == 0
            || Architectures.Contains(architecture.ToString(), StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Whether the tool is offered on the computer Tammi is running on.
    /// </summary>
    public bool IsOfferedHere() => IsOfferedOn(CurrentOperatingSystem, RuntimeInformation.OSArchitecture);

    /// <summary>
    /// The name of the operating system Tammi is running on, as the file names it: <c>windows</c>, <c>linux</c> or
    /// <c>macos</c>.
    /// </summary>
    public static string CurrentOperatingSystem =>
        OperatingSystem.IsWindows() ? "windows"
        : OperatingSystem.IsMacOS() ? "macos"
        : "linux";

    /// <inheritdoc />
    public bool Equals(RepositoryTool? other) =>
        other is not null
        && Name == other.Name
        && Command == other.Command
        && WorkingDirectory == other.WorkingDirectory
        && Launch == other.Launch
        && OperatingSystems.SequenceEqual(other.OperatingSystems)
        && Architectures.SequenceEqual(other.Architectures);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Name, Command, WorkingDirectory, Launch);
}
