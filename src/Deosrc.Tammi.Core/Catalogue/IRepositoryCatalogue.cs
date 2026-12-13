namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// The Repository Catalogue: the app-level list of known repositories, collected from the repository sources.
/// </summary>
/// <remarks>
/// The catalogue is scanned the first time it's asked for (<see cref="GetAsync"/>). After that it's scanned again on
/// request (<see cref="RescanAsync"/>), when the Monitored Folders or manually added local repositories change in the
/// settings, when folders are added to, removed from or renamed in a Monitored Folder, and when integrations are added or
/// removed.
/// </remarks>
public interface IRepositoryCatalogue
{
    /// <summary>
    /// The catalogue from the latest scan, or <see cref="RepositoryCatalogueSnapshot.Empty"/> before the first. While a
    /// scan is waiting for integrations, it's the catalogue so far (see
    /// <see cref="RepositoryCatalogueSnapshot.IsComplete"/>): the local sources are shown as soon as they're scanned.
    /// </summary>
    RepositoryCatalogueSnapshot Current { get; }

    /// <summary>
    /// Whether a scan is running.
    /// </summary>
    bool IsScanning { get; }

    /// <summary>
    /// Raised when a scan starts, when it ends, and while it runs when <see cref="Current"/> has more to show (the
    /// local sources are scanned, or an integration is read). It can be raised on any thread.
    /// </summary>
    event Action? Changed;

    /// <summary>
    /// Returns the catalogue, scanning it first if it hasn't been scanned yet.
    /// </summary>
    Task<RepositoryCatalogueSnapshot> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Scans the repository sources again. If a scan is running, it waits for it and then scans again, so the
    /// result reflects the sources as they are now.
    /// </summary>
    Task<RepositoryCatalogueSnapshot> RescanAsync(CancellationToken cancellationToken = default);
}
