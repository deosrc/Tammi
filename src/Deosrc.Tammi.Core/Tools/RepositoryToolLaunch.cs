namespace Deosrc.Tammi.Core.Tools;

/// <summary>
/// How a repository tool (see <see cref="RepositoryTool"/>) runs its command: its <c>type</c> in
/// <c>.tammi/tools.jsonc</c>, written in lower case (<c>terminal</c> or <c>shell</c>).
/// </summary>
public enum RepositoryToolLaunch
{
    /// <summary>
    /// In a new terminal tab of the Workspace View: the terminal shell starts in the tool's working directory and the
    /// command is typed into it, so its output can be seen and the shell stays open when it ends.
    /// </summary>
    Terminal,

    /// <summary>
    /// In the background, by the platform's shell (<c>/bin/sh -c</c> on Linux, PowerShell's <c>-Command</c> on
    /// Windows), without a window or output, e.g. to start a desktop app. It keeps running when Tammi exits.
    /// </summary>
    Shell,
}
