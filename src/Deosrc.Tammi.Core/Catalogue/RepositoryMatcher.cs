using Deosrc.Tammi.Core.Git;
using Deosrc.Tammi.Core.Integrations;

namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// Matches local clones to the repositories the integrations list, so each repository is one catalogue entry.
/// </summary>
/// <remarks>
/// <para>
/// A clone matches an integration repository when any of its remotes' fetch or push URLs is one of the repository's
/// clone URLs. URLs are compared by host and path (see <see cref="GitRemoteUrls.IsSameRepository"/>), so HTTPS and SSH
/// forms match.
/// </para>
/// <para>
/// A clone can match several integration repositories, e.g. a fork through <c>origin</c> and its upstream repository
/// through <c>upstream</c>, or the same repository through two integrations. It's still one entry, with all of them.
/// Integration repositories no clone matches are Remote-only Repositories. Those with a clone URL in common (the same
/// repository listed by two integrations) are one entry.
/// </para>
/// </remarks>
public static class RepositoryMatcher
{
    /// <summary>
    /// Matches <paramref name="localRepositories"/> to <paramref name="integrationRepositories"/>.
    /// </summary>
    /// <param name="localRepositories">The local clones. Their integration repositories are replaced.</param>
    /// <param name="integrationRepositories">The integrations' repositories, in the order they were read.</param>
    public static MatchedRepositories Match(
        IReadOnlyList<CatalogueRepository> localRepositories,
        IReadOnlyList<IntegrationRepository> integrationRepositories)
    {
        ArgumentNullException.ThrowIfNull(localRepositories);
        ArgumentNullException.ThrowIfNull(integrationRepositories);

        // Each clone URL's host and path, to the integration repositories (by index, so they keep their order) with it.
        var byUrl = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < integrationRepositories.Count; index++)
        {
            foreach (string key in KeysOf(integrationRepositories[index].CloneUrls))
            {
                if (!byUrl.TryGetValue(key, out var indexes))
                {
                    byUrl[key] = indexes = [];
                }

                if (!indexes.Contains(index))
                {
                    indexes.Add(index);
                }
            }
        }

        var matched = new bool[integrationRepositories.Count];
        var local = new List<CatalogueRepository>(localRepositories.Count);
        foreach (CatalogueRepository repository in localRepositories)
        {
            var urls = repository.Remotes.SelectMany(remote => remote.PushUrl is null
                ? [remote.Url]
                : new[] { remote.Url, remote.PushUrl });
            int[] matches =
            [
                .. KeysOf(urls)
                    .SelectMany(key => byUrl.GetValueOrDefault(key) ?? [])
                    .Distinct()
                    .Order(),
            ];
            foreach (int index in matches)
            {
                matched[index] = true;
            }

            local.Add(repository with
            {
                IntegrationRepositories = [.. matches.Select(index => integrationRepositories[index])],
            });
        }

        return new MatchedRepositories(local, GroupRemoteOnly(integrationRepositories, matched));
    }

    /// <summary>
    /// Makes a Remote-only Repository of each integration repository no clone matched, putting those with a clone URL
    /// in common together.
    /// </summary>
    private static IReadOnlyList<RemoteOnlyRepository> GroupRemoteOnly(
        IReadOnlyList<IntegrationRepository> integrationRepositories,
        bool[] matched)
    {
        var groups = new List<List<IntegrationRepository>>();
        var groupOfKey = new Dictionary<string, List<IntegrationRepository>>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < integrationRepositories.Count; index++)
        {
            if (matched[index])
            {
                continue;
            }

            IntegrationRepository repository = integrationRepositories[index];
            string[] keys = [.. KeysOf(repository.CloneUrls)];
            var group = keys.Select(key => groupOfKey.GetValueOrDefault(key)).FirstOrDefault(group => group is not null);
            if (group is null)
            {
                group = [];
                groups.Add(group);
            }

            if (!group.Contains(repository))
            {
                group.Add(repository);
            }

            foreach (string key in keys)
            {
                groupOfKey.TryAdd(key, group);
            }
        }

        return
        [
            .. groups
                .Select(group => new RemoteOnlyRepository(group))
                .OrderBy(repository => repository.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(repository => repository.FullName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(repository => repository.Key, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// The host and path of each URL that has them, e.g. <c>github.com/acme/api</c>. Local paths are left out.
    /// </summary>
    private static IEnumerable<string> KeysOf(IEnumerable<string> urls)
    {
        foreach (string url in urls)
        {
            if (GitRemoteUrls.TryGetHostAndPath(url, out string? host, out string? path))
            {
                yield return $"{host}/{path}";
            }
        }
    }
}
