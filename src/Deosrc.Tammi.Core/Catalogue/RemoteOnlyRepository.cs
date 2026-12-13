using Deosrc.Tammi.Core.Integrations;

namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// A repository in the Repository Catalogue that's known only through integrations: no local clone has a remote
/// matching it.
/// </summary>
public sealed record RemoteOnlyRepository
{
    /// <param name="integrationRepositories">
    /// The repository as each integration knows it. It is usually one, but several integrations can list the same
    /// repository (the same clone URL).
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="integrationRepositories"/> is empty.</exception>
    public RemoteOnlyRepository(IReadOnlyList<IntegrationRepository> integrationRepositories)
    {
        ArgumentNullException.ThrowIfNull(integrationRepositories);
        if (integrationRepositories.Count == 0)
        {
            throw new ArgumentException("A Remote-only Repository needs an integration repository.",
                nameof(integrationRepositories));
        }

        IntegrationRepositories = integrationRepositories;
    }

    /// <summary>
    /// The repository as each integration knows it, in the order the integrations were read. Never empty.
    /// </summary>
    public IReadOnlyList<IntegrationRepository> IntegrationRepositories { get; }

    /// <summary>
    /// The repository's name, e.g. <c>api</c>.
    /// </summary>
    public string Name => IntegrationRepositories[0].Name;

    /// <summary>
    /// The owner and name, e.g. <c>acme/api</c>.
    /// </summary>
    public string FullName => IntegrationRepositories[0].FullName;

    /// <summary>
    /// Identifies the repository among the catalogue's Remote-only Repositories, e.g. <c>github:acme/api</c>.
    /// </summary>
    public string Key => $"{IntegrationRepositories[0].Source}:{FullName}";
}
