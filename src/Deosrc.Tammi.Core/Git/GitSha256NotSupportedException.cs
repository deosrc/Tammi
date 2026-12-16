namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// The repository uses SHA-256 object IDs, which libgit2 can't read, though the git CLI can.
/// </summary>
public sealed class GitSha256NotSupportedException(string path, Exception? innerException = null)
    : GitException(
        "This repository uses SHA-256, which Tammi doesn't support yet. Only SHA-1 repositories work.",
        innerException)
{
    /// <summary>
    /// The path that was opened.
    /// </summary>
    public string Path { get; } = path;
}
