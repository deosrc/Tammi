namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// Whether an orphaned folder was deleted.
/// </summary>
/// <param name="Path">The folder's full path.</param>
/// <param name="Error">Why it wasn't deleted, or <see langword="null"/> if it was.</param>
public sealed record OrphanedFolderDeletionResult(string Path, string? Error)
{
    public bool Succeeded => Error is null;
}
