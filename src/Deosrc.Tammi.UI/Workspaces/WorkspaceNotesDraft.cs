namespace Deosrc.Tammi.UI.Workspaces;

/// <summary>
/// A workspace's notes while they're being edited. It's kept by <see cref="WorkspaceViewState"/>, so what's typed
/// survives leaving the dashboard and coming back.
/// </summary>
public sealed class WorkspaceNotesDraft
{
    /// <summary>
    /// The summary note.
    /// </summary>
    public string Summary { get; set; } = "";

    /// <summary>
    /// The detail note.
    /// </summary>
    public string Detail { get; set; } = "";
}
