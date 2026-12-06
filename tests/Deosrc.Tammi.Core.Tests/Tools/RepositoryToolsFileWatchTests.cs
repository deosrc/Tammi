using Deosrc.Tammi.Core.Tests.Catalogue;
using Deosrc.Tammi.Core.Tools;

namespace Deosrc.Tammi.Core.Tests.Tools;

public sealed class RepositoryToolsFileWatchTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FakeFileSystemWatchService _watchService = new();
    private int _changes;

    public void Dispose() => _folder.Dispose();

    private string TammiFolder => Path.Combine(_folder.Path, ".tammi");

    private RepositoryToolsFileWatch Watch() => new(_watchService, _folder.Path, () => Interlocked.Increment(ref _changes));

    [Fact]
    public void WithoutTammiFolder_WatchesOnlyTheRepositorysOwnFolder()
    {
        using var watch = Watch();

        Assert.Equal([_folder.Path], _watchService.WatchedFolders);
        Assert.False(_watchService.OptionsFor(_folder.Path).IncludeSubdirectories);
    }

    [Fact]
    public void WithTammiFolder_WatchesItToo()
    {
        Directory.CreateDirectory(TammiFolder);

        using var watch = Watch();

        Assert.Equal([_folder.Path, TammiFolder], _watchService.WatchedFolders);
        Assert.False(_watchService.OptionsFor(TammiFolder).IncludeSubdirectories);
    }

    [Fact]
    public void ChangeInTammiFolder_IsReported()
    {
        Directory.CreateDirectory(TammiFolder);
        using var watch = Watch();

        _watchService.RaiseChange(TammiFolder, Path.Combine(TammiFolder, "tools.jsonc"));

        Assert.Equal(1, _changes);
    }

    [Fact]
    public void OtherChangeInTheRepository_IsIgnored()
    {
        using var watch = Watch();

        _watchService.RaiseChange(_folder.Path, Path.Combine(_folder.Path, "README.md"));

        Assert.Equal(0, _changes);
    }

    [Fact]
    public void TammiFolderMade_IsReported_AndWatched()
    {
        using var watch = Watch();
        Directory.CreateDirectory(TammiFolder);

        _watchService.RaiseChange(_folder.Path, TammiFolder);

        Assert.Equal(1, _changes);
        Assert.Contains(TammiFolder, _watchService.WatchedFolders);
        _watchService.RaiseChange(TammiFolder, Path.Combine(TammiFolder, "tools.jsonc"));
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void TammiFolderDeleted_StopsWatchingIt()
    {
        Directory.CreateDirectory(TammiFolder);
        using var watch = Watch();
        Directory.Delete(TammiFolder);

        _watchService.RaiseChange(_folder.Path, TammiFolder);

        Assert.Equal(1, _changes);
        Assert.Equal([_folder.Path], _watchService.WatchedFolders);
    }

    [Fact]
    public void Dispose_StopsWatching()
    {
        Directory.CreateDirectory(TammiFolder);

        Watch().Dispose();

        Assert.Empty(_watchService.WatchedFolders);
    }

    [Fact]
    public void WatchFailing_DoesNotThrow()
    {
        _watchService.FailWatches = true;

        using var watch = Watch();

        Assert.Empty(_watchService.WatchedFolders);
    }
}
