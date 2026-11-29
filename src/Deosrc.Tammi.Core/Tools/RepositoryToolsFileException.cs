namespace Deosrc.Tammi.Core.Tools;

/// <summary>
/// A tool can't be added to a repository's <c>.tammi/tools.jsonc</c>: the file isn't valid, or the tool has a mistake.
/// The message says which, as sentences to show the user.
/// </summary>
public sealed class RepositoryToolsFileException : Exception
{
    /// <summary>
    /// Creates the exception.
    /// </summary>
    public RepositoryToolsFileException()
    {
    }

    /// <summary>
    /// Creates the exception with a message to show the user.
    /// </summary>
    public RepositoryToolsFileException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Creates the exception with a message to show the user, and what caused it.
    /// </summary>
    public RepositoryToolsFileException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
