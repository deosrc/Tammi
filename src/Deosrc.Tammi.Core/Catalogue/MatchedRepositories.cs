namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// The Repository Catalogue's entries once local clones have been matched to integration repositories (see
/// <see cref="RepositoryMatcher.Match"/>).
/// </summary>
/// <param name="LocalRepositories">The local clones, in the order given, with the integration repositories each matches.</param>
/// <param name="RemoteOnlyRepositories">The integration repositories no clone matches, in name order.</param>
public sealed record MatchedRepositories(
    IReadOnlyList<CatalogueRepository> LocalRepositories,
    IReadOnlyList<RemoteOnlyRepository> RemoteOnlyRepositories);
