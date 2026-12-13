using Deosrc.Tammi.Core.Integrations;

namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// What the Repository Catalogue read from an integration in a scan.
/// </summary>
/// <param name="Id">The integration's <see cref="IIntegration.Id"/>.</param>
/// <param name="Name">The integration's name.</param>
/// <param name="Repositories">Its repositories, or none if they couldn't be read.</param>
/// <param name="Problem">Why they couldn't be read, or <see langword="null"/>.</param>
internal sealed record IntegrationRead(
    string Id,
    string Name,
    IReadOnlyList<IntegrationRepository> Repositories,
    string? Problem);
