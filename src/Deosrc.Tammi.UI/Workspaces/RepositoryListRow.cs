using Deosrc.Tammi.Core.Catalogue;
using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;

namespace Deosrc.Tammi.UI.Workspaces;

/// <summary>
/// A row of the Repositories page: a catalogued repository and, for a Local Repository, its git state once that's been
/// read. A Remote-only Repository has no git state.
/// </summary>
public sealed record RepositoryListRow
{
    /// <summary>
    /// The Local Repository, or <see langword="null"/> for a Remote-only Repository.
    /// </summary>
    public CatalogueRepository? Repository { get; init; }

    /// <summary>
    /// The Remote-only Repository, or <see langword="null"/> for a Local Repository.
    /// </summary>
    public RemoteOnlyRepository? RemoteOnly { get; init; }

    /// <summary>
    /// The names of the integrations the repository is part of, in order. Empty for a clone no integration lists.
    /// </summary>
    public IReadOnlyList<string> Integrations { get; init; } = [];

    /// <summary>
    /// Whether integrations are still being read, so the repository may be part of more of them than
    /// <see cref="Integrations"/> says yet.
    /// </summary>
    public bool IntegrationsPending { get; init; }

    /// <summary>
    /// Whether the state has been read yet. Until then the row shows placeholders. A Remote-only Repository's row is
    /// always loaded.
    /// </summary>
    public bool IsLoaded { get; init; }

    /// <summary>
    /// The git status, or <see langword="null"/> if it hasn't been read or couldn't be, or the repository is
    /// remote-only.
    /// </summary>
    public RepositoryStatus? Status { get; init; }

    /// <summary>
    /// How many workspaces have a worktree of the repository.
    /// </summary>
    public int WorkspaceCount { get; init; }

    /// <summary>
    /// Why the status couldn't be read, or <see langword="null"/>.
    /// </summary>
    public string? Problem { get; init; }

    /// <summary>
    /// Identifies the row: the Local Repository's path, or the Remote-only Repository's key.
    /// </summary>
    public string Key => Repository?.Path ?? $"remote:{RemoteOnly?.Key}";

    /// <summary>
    /// The repository's name.
    /// </summary>
    public string Name => Repository?.Name ?? RemoteOnly?.Name ?? "";

    /// <summary>
    /// Whether the repository is known only through integrations.
    /// </summary>
    public bool IsRemoteOnly => Repository is null;

    /// <summary>
    /// The integration repositories the row's repository is, or matches.
    /// </summary>
    public IReadOnlyList<IntegrationRepository> IntegrationRepositories =>
        Repository?.IntegrationRepositories ?? RemoteOnly?.IntegrationRepositories ?? [];
}
