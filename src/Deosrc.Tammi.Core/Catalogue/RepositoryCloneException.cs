namespace Deosrc.Tammi.Core.Catalogue;

/// <summary>
/// A repository couldn't be cloned (see <see cref="RepositoryCloner.CloneAsync"/>), or a cancelled clone couldn't be
/// removed again.
/// </summary>
public sealed class RepositoryCloneException : Exception
{
    /// <summary>
    /// Creates the exception.
    /// </summary>
    /// <param name="message">What went wrong, for showing to the user.</param>
    /// <param name="cleanupProblems">What couldn't be removed again, for showing to the user.</param>
    /// <param name="innerException">The cause, if there's one.</param>
    public RepositoryCloneException(
        string message,
        IReadOnlyList<string>? cleanupProblems = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        CleanupProblems = cleanupProblems ?? [];
    }

    /// <summary>
    /// What was left on disk because it couldn't be removed, e.g. a partial clone whose files were still in use.
    /// Empty when everything the clone created was removed.
    /// </summary>
    public IReadOnlyList<string> CleanupProblems { get; }

    /// <summary>
    /// Whether the clone was cancelled, rather than failing.
    /// </summary>
    public bool WasCancelled => InnerException is OperationCanceledException;
}
