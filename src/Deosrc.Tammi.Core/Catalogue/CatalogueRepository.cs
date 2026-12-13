using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;

namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// A Local Repository in the Repository Catalogue: a clone on disk, found in a Monitored Folder or added manually.
/// </summary>
/// <remarks>
/// A repository found by both local sources is listed once, with both. Its <see cref="IntegrationRepositories"/> are
/// the integration repositories its remotes match (see <see cref="RepositoryMatcher"/>). Repositories known only
/// through integrations are <see cref="RemoteOnlyRepository"/>s.
/// </remarks>
public sealed record CatalogueRepository
{
    /// <summary>
    /// The full path of the Local Repository's working directory.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// The repository's name: its folder's name, e.g. <c>api</c>.
    /// </summary>
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>
    /// The repository's remotes, in name order. A repository can have none.
    /// </summary>
    public IReadOnlyList<GitRemote> Remotes { get; init; } = [];

    /// <summary>
    /// Whether the repository was added manually, in the Repositories settings.
    /// </summary>
    public bool IsManuallyAdded { get; init; }

    /// <summary>
    /// The Monitored Folders the repository was found in. It is usually one, but Monitored Folders can overlap.
    /// </summary>
    public IReadOnlyList<string> MonitoredFolders { get; init; } = [];

    /// <summary>
    /// The integration repositories the clone's remotes match, in the order the integrations were read. It's empty for
    /// a clone no integration lists, and can be several, e.g. a fork and its upstream repository.
    /// </summary>
    public IReadOnlyList<IntegrationRepository> IntegrationRepositories { get; init; } = [];
}
