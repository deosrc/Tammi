using Deosrc.Tammi.Core.Integrations;

namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// The Repository Catalogue as it was at the end of a scan.
/// </summary>
/// <remarks>
/// Each repository is listed once: as a Local Repository in <see cref="Repositories"/> if it has a clone, with the
/// integration repositories it matches, or otherwise in <see cref="RemoteOnlyRepositories"/>.
/// </remarks>
public sealed record RepositoryCatalogueSnapshot
{
    /// <summary>
    /// The catalogue before its first scan.
    /// </summary>
    public static RepositoryCatalogueSnapshot Empty { get; } = new();

    /// <summary>
    /// The catalogue's Local Repositories, in name order, then path order.
    /// </summary>
    public IReadOnlyList<CatalogueRepository> Repositories { get; init; } = [];

    /// <summary>
    /// The catalogue's Remote-only Repositories: those the integrations list that no clone matches, in name order.
    /// </summary>
    public IReadOnlyList<RemoteOnlyRepository> RemoteOnlyRepositories { get; init; } = [];

    /// <summary>
    /// The names of the integrations read, by <see cref="IIntegration.Id"/>, including those that couldn't be read.
    /// </summary>
    public IReadOnlyDictionary<string, string> IntegrationNames { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// The sources that couldn't be catalogued: the local ones, in the order they're in the settings, then the
    /// integrations.
    /// </summary>
    public IReadOnlyList<CatalogueProblem> Problems { get; init; } = [];

    /// <summary>
    /// The names of the integrations still being read, while a scan is running: their repositories are those from the
    /// last scan, or none. Empty once the scan has finished.
    /// </summary>
    public IReadOnlyList<string> PendingIntegrations { get; init; } = [];

    /// <summary>
    /// Whether every source has been read: <see langword="false"/> for the catalogue shown while integrations are
    /// still being read.
    /// </summary>
    public bool IsComplete => PendingIntegrations.Count == 0;

    /// <summary>
    /// When the scan finished, or <c>null</c> before the first scan and while integrations are still being read.
    /// </summary>
    public DateTimeOffset? ScannedAt { get; init; }

    /// <summary>
    /// The names of the integrations <paramref name="repositories"/> come from, each once, in order. An integration
    /// that's no longer known is named by its ID.
    /// </summary>
    public IReadOnlyList<string> IntegrationNamesOf(IEnumerable<IntegrationRepository> repositories)
    {
        ArgumentNullException.ThrowIfNull(repositories);
        return
        [
            .. repositories
                .Select(repository => repository.Source)
                .Distinct(StringComparer.Ordinal)
                .Select(source => IntegrationNames.GetValueOrDefault(source) ?? source),
        ];
    }
}
