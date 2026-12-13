namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// A repository source that couldn't be catalogued: a Monitored Folder or manually added local repository (e.g.
/// because it's missing), or an integration whose repositories couldn't be read.
/// </summary>
/// <param name="Source">
/// The Monitored Folder or repository, as it is in the settings, or the integration's name.
/// </param>
/// <param name="Message">What's wrong, for showing to the user.</param>
public sealed record CatalogueProblem(string Source, string Message)
{
    /// <summary>
    /// The <see cref="Integrations.IIntegration.Id"/> of the integration that couldn't be read, or
    /// <see langword="null"/> for a local source.
    /// </summary>
    public string? IntegrationId { get; init; }
}
