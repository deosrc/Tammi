using Deosrc.Tammi.Core.Integrations;

namespace Deosrc.Tammi.Core.Tests.Catalogue;

/// <summary>
/// A repository integration whose reads wait until the test releases them, to see the catalogue while it's read.
/// </summary>
internal sealed class HeldRepositoryIntegration(string id, params IntegrationRepository[] repositories)
    : IRepositoryIntegration
{
    private TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Id { get; } = id;

    public string Name => $"Held ({Id})";

    /// <summary>
    /// Lets the waiting read, and any later ones until <see cref="Hold"/>, finish.
    /// </summary>
    public void Release() => _release.TrySetResult();

    /// <summary>
    /// Makes the next reads wait again.
    /// </summary>
    public void Hold() => _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<IReadOnlyList<IntegrationRepository>> GetRepositoriesAsync(
        CancellationToken cancellationToken = default)
    {
        await _release.Task.WaitAsync(cancellationToken);
        return repositories;
    }
}
