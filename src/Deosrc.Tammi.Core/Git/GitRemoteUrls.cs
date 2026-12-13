namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Reads parts of git remote URLs, in any of the forms git accepts: <c>https://host/owner/repo.git</c>,
/// <c>ssh://git@host/owner/repo</c>, <c>git@host:owner/repo.git</c> and local paths.
/// </summary>
public static class GitRemoteUrls
{
    /// <summary>
    /// Returns the owner of the repository a remote URL points at: the path's second-to-last part, e.g. <c>acme</c> for
    /// <c>git@github.com:acme/api.git</c> or <c>https://github.com/acme/api</c>.
    /// </summary>
    /// <returns>The owner, or <see langword="null"/> if the path has no part before the repository's name.</returns>
    public static string? GetOwner(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        string path = GetPath(url.Trim());
        string[] parts = path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? parts[^2] : null;
    }

    /// <summary>
    /// Whether a remote URL is an HTTP or HTTPS URL, e.g. <c>https://github.com/acme/api.git</c>. Any other URL with a
    /// host, e.g. <c>git@github.com:acme/api.git</c> or <c>ssh://git@github.com/acme/api</c>, is cloned over SSH.
    /// </summary>
    public static bool IsHttp(string? url) =>
        !string.IsNullOrWhiteSpace(url)
        && (url.TrimStart().StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || url.TrimStart().StartsWith("http://", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether a remote URL is an SSH URL: <c>ssh://[user@]host/path</c> or git's scp-like
    /// <c>[user@]host:path</c>, e.g. <c>git@github.com:acme/api.git</c>.
    /// </summary>
    public static bool IsSsh(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || Normalise(url) is null)
        {
            return false;
        }

        url = url.Trim();
        int scheme = url.IndexOf("://", StringComparison.Ordinal);
        return scheme < 0
            || url[..scheme].Equals("ssh", StringComparison.OrdinalIgnoreCase)
            || url[..scheme].Equals("git+ssh", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether a remote URL points at the repository at <paramref name="repositoryUrl"/> (e.g. its web page or another
    /// clone URL). The host and path are compared, ignoring case, the scheme, user, port and a trailing <c>.git</c>, so
    /// <c>git@github.com:acme/api.git</c> matches <c>https://github.com/acme/api</c>.
    /// </summary>
    public static bool IsSameRepository(string? url, string? repositoryUrl) =>
        Normalise(url) is { } normalised
        && string.Equals(normalised, Normalise(repositoryUrl), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the host and path of a remote URL with a host, e.g. <c>github.com</c> and <c>acme/api</c> for
    /// <c>git@github.com:acme/api.git</c>. The user, port, a trailing <c>/</c> and a trailing <c>.git</c> are left out.
    /// </summary>
    /// <returns>Whether the URL has a host and a path, unlike a local path.</returns>
    public static bool TryGetHostAndPath(
        string? url,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? host,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? path)
    {
        host = path = null;
        if (Normalise(url) is not { } normalised)
        {
            return false;
        }

        int slash = normalised.IndexOf('/');
        host = normalised[..slash];
        path = normalised[(slash + 1)..];
        return true;
    }

    /// <summary>
    /// Returns <c>host/path</c> for a URL with a host, without a trailing <c>/</c> or <c>.git</c>, or
    /// <see langword="null"/> for a local path.
    /// </summary>
    private static string? Normalise(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        url = url.Trim();
        string? host = GetHost(url);
        if (string.IsNullOrEmpty(host))
        {
            return null;
        }

        string path = GetPath(url).Replace('\\', '/').Trim('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^".git".Length];
        }

        return path.Length == 0 ? null : $"{host}/{path}";
    }

    /// <summary>
    /// The host of a URL, without the user or port, or <see langword="null"/> for a local path.
    /// </summary>
    private static string? GetHost(string url)
    {
        string authority;
        int scheme = url.IndexOf("://", StringComparison.Ordinal);
        if (scheme > 0)
        {
            if (url[..scheme].Equals("file", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string rest = url[(scheme + 3)..];
            int slash = rest.IndexOf('/');
            authority = slash < 0 ? rest : rest[..slash];
        }
        else
        {
            int colon = url.IndexOf(':');
            int firstSlash = url.IndexOfAny(['/', '\\']);
            if (colon <= 1 || (firstSlash >= 0 && firstSlash < colon))
            {
                return null;
            }

            authority = url[..colon];
        }

        int at = authority.LastIndexOf('@');
        if (at >= 0)
        {
            authority = authority[(at + 1)..];
        }

        int port = authority.LastIndexOf(':');
        if (port >= 0 && !authority.EndsWith(']'))
        {
            authority = authority[..port];
        }

        return authority;
    }

    /// <summary>
    /// The path part of a remote URL, without a query or fragment.
    /// </summary>
    private static string GetPath(string url)
    {
        int scheme = url.IndexOf("://", StringComparison.Ordinal);
        if (scheme > 0)
        {
            // scheme://[user@]host[:port]/path
            string rest = url[(scheme + 3)..];
            int slash = rest.IndexOf('/');
            string path = slash < 0 ? string.Empty : rest[slash..];
            int end = path.IndexOfAny(['?', '#']);
            return end < 0 ? path : path[..end];
        }

        // scp-like syntax, [user@]host:path. Git treats it as a local path if there's a slash before the colon, and
        // a single letter before the colon is a Windows drive.
        int colon = url.IndexOf(':');
        if (colon > 1)
        {
            int firstSlash = url.IndexOfAny(['/', '\\']);
            if (firstSlash < 0 || firstSlash > colon)
            {
                return url[(colon + 1)..];
            }
        }

        return url;
    }
}
