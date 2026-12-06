namespace Deosrc.Tammi.Core.Tools;

/// <summary>
/// The parts of the Tools section, in the order they're listed, with a divider between them.
/// </summary>
public enum ToolGroup
{
    /// <summary>
    /// The Terminal, then the file manager.
    /// </summary>
    Main,

    /// <summary>
    /// The other predefined tools and the custom tools, from Tammi's own settings.
    /// </summary>
    Tammi,

    /// <summary>
    /// The tools repositories define in their own files.
    /// </summary>
    Repository,
}
