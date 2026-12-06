using Deosrc.Tammi.Core.Platform;

namespace Deosrc.Tammi.Core.Tools;

/// <summary>
/// Watches a repository's <c>.tammi/tools.jsonc</c> (see <see cref="RepositoryToolsFile"/>), e.g. for a repository's tab,
/// which has no git status monitor to notice it changing.
/// </summary>
/// <remarks>
/// It watches only the repository's own folder (not its subfolders), to see the <c>.tammi</c> folder come and go, and
/// the <c>.tammi</c> folder while it exists, so a large repository doesn't need a watch of every folder. If watching
/// fails (e.g. the system's limit of watches is reached), changes aren't seen.
/// </remarks>
public sealed class RepositoryToolsFileWatch : IDisposable
{
    private readonly IFileSystemWatchService _watchService;
    private readonly string _repositoryFolder;
    private readonly string _tammiFolder;
    private readonly Action _onChanged;
    private readonly Lock _lock = new();
    private IDisposable? _repositoryWatch;
    private IDisposable? _tammiWatch;
    private bool _disposed;

    /// <summary>
    /// Starts watching.
    /// </summary>
    /// <param name="watchService">Watches the folders.</param>
    /// <param name="repositoryFolder">The repository's folder.</param>
    /// <param name="onChanged">
    /// Called, on a background thread, when the file may have changed: read it again to see.
    /// </param>
    public RepositoryToolsFileWatch(IFileSystemWatchService watchService, string repositoryFolder, Action onChanged)
    {
        ArgumentNullException.ThrowIfNull(watchService);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryFolder);
        ArgumentNullException.ThrowIfNull(onChanged);

        _watchService = watchService;
        _repositoryFolder = Path.TrimEndingDirectorySeparator(repositoryFolder);
        _tammiFolder = Path.GetDirectoryName(RepositoryToolsFile.PathIn(_repositoryFolder))!;
        _onChanged = onChanged;

        lock (_lock)
        {
            _repositoryWatch = TryWatch(_repositoryFolder, OnRepositoryChanged);
            UpdateTammiWatch();
        }
    }

    /// <summary>
    /// Stops watching.
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _repositoryWatch?.Dispose();
            _tammiWatch?.Dispose();
            _repositoryWatch = null;
            _tammiWatch = null;
        }
    }

    private void OnRepositoryChanged(FileSystemChanges changes)
    {
        // Only the .tammi folder matters among the repository's own entries.
        if (!changes.RescanRequired
            && changes.Error is null
            && !changes.Paths.Any(path => FileSystemPaths.Comparer.Equals(Path.TrimEndingDirectorySeparator(path), _tammiFolder)))
        {
            return;
        }

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            // The .tammi folder may have been made, deleted or replaced.
            _tammiWatch?.Dispose();
            _tammiWatch = null;
            UpdateTammiWatch();
        }

        _onChanged();
    }

    private void OnTammiChanged(FileSystemChanges changes)
    {
        if (changes.Error is not null)
        {
            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                // Watching may have stopped, so it's started again.
                _tammiWatch?.Dispose();
                _tammiWatch = null;
                UpdateTammiWatch();
            }
        }

        if (!Volatile.Read(ref _disposed))
        {
            _onChanged();
        }
    }

    private void UpdateTammiWatch()
    {
        if (_tammiWatch is null && Directory.Exists(_tammiFolder))
        {
            _tammiWatch = TryWatch(_tammiFolder, OnTammiChanged);
        }
    }

    private IDisposable? TryWatch(string folder, Action<FileSystemChanges> onChanged)
    {
        try
        {
            return _watchService.Watch(folder, onChanged, new FileSystemWatchOptions { IncludeSubdirectories = false });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
