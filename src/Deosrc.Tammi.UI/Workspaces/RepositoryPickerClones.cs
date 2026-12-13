using System.Runtime.CompilerServices;
using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Settings;
using Deosrc.Tammi.Core.Workspaces;

namespace Deosrc.Tammi.UI.Workspaces;

/// <summary>
/// The <see cref="RepositoryPickerClone"/> of each Create Workspace and Edit Workspace draft, kept as long as the draft.
/// </summary>
public sealed class RepositoryPickerClones(
    IRepositoryCatalogue catalogue,
    RepositoryCloner cloner,
    ISettingsStore settings,
    IGitWorktreeService worktrees)
{
    private readonly ConditionalWeakTable<WorkspaceDraft, RepositoryPickerClone> _clones = [];

    /// <summary>
    /// Returns the draft's clone state, creating it the first time.
    /// </summary>
    public RepositoryPickerClone For(WorkspaceDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return _clones.GetValue(draft, key => new RepositoryPickerClone(key, catalogue, cloner, settings, worktrees));
    }
}
