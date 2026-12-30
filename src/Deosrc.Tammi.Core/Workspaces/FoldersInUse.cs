using Deosrc.Tammi.Core.Platform;

namespace Deosrc.Tammi.Core.Workspaces;

/// <summary>
/// The folders Tammi is filling but doesn't know yet, such as a Workspace Folder being created, so they aren't taken
/// for orphaned folders meanwhile (see <see cref="OrphanedWorkspaces"/>).
/// </summary>
public sealed class FoldersInUse
{
    private readonly Lock _lock = new();
    private readonly List<string> _paths = [];

    /// <summary>
    /// The folders claimed at the moment.
    /// </summary>
    public IReadOnlyList<string> Paths
    {
        get
        {
            lock (_lock)
            {
                return [.. _paths];
            }
        }
    }

    /// <summary>
    /// Marks <paramref name="path"/> as in use until the result is disposed.
    /// </summary>
    public IDisposable Claim(string path)
    {
        path = FileSystemPaths.Normalize(path);
        lock (_lock)
        {
            _paths.Add(path);
        }

        return new Claimed(this, path);
    }

    private void Release(string path)
    {
        lock (_lock)
        {
            _paths.Remove(path);
        }
    }

    private sealed class Claimed(FoldersInUse folders, string path) : IDisposable
    {
        private FoldersInUse? _folders = folders;

        public void Dispose() => Interlocked.Exchange(ref _folders, null)?.Release(path);
    }
}
