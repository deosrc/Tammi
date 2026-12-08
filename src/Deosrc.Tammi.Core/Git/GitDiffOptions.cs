namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// What a file's diff is computed with. These only change what's shown, never the files.
/// </summary>
/// <param name="ContextLines">How many unchanged lines are shown around each change.</param>
public sealed record GitDiffOptions(int ContextLines = GitDiffOptions.DefaultContextLines)
{
    /// <summary>The <see cref="ContextLines"/> git uses unless told otherwise.</summary>
    public const int DefaultContextLines = 5;

    /// <summary>The most <see cref="ContextLines"/> allowed.</summary>
    public const int MaxContextLines = 100;

    /// <summary>
    /// The <c>git diff</c> arguments that choose the context.
    /// </summary>
    public IReadOnlyList<string> ToArguments() => [$"-U{Math.Clamp(ContextLines, 0, MaxContextLines)}"];
}
