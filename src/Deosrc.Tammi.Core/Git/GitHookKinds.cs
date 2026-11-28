namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// The hooks git runs (see <c>git help hooks</c>). A file in the hooks folder with any other name is never run.
/// </summary>
public static class GitHookKinds
{
    /// <summary>
    /// The hook git runs after a checkout, including when a worktree is added, so it can set up a new worktree.
    /// </summary>
    public const string PostCheckout = "post-checkout";

    /// <summary>
    /// The hooks, in alphabetical order.
    /// </summary>
    public static IReadOnlyList<GitHookKind> All { get; } =
    [
        new("applypatch-msg", "Before git am records a patch, with its message"),
        new("commit-msg", "Before a commit is recorded, with its message"),
        new("fsmonitor-watchman", "When git asks a file system monitor what has changed"),
        new("p4-changelist", "Before git p4 submit, with the changelist's message"),
        new("p4-post-changelist", "After git p4 submit succeeds"),
        new("p4-pre-submit", "Before git p4 submit"),
        new("p4-prepare-changelist", "Before git p4 submit opens its message editor"),
        new("post-applypatch", "After git am records a patch"),
        new(PostCheckout, "After a checkout or switch, a clone, and when a worktree is added"),
        new("post-commit", "After a commit is recorded"),
        new("post-index-change", "After the index is written"),
        new("post-merge", "After a merge, including a pull"),
        new("post-receive", "In a remote, after a push has updated its refs"),
        new("post-rewrite", "After commits are rewritten by an amend or a rebase"),
        new("post-update", "In a remote, after a push has updated its refs"),
        new("pre-applypatch", "Before git am commits a patch"),
        new("pre-auto-gc", "Before git gc --auto"),
        new("pre-commit", "Before a commit's message is asked for"),
        new("pre-merge-commit", "Before a merge commit is recorded"),
        new("pre-push", "Before a push sends anything"),
        new("pre-rebase", "Before a rebase starts"),
        new("pre-receive", "In a remote, before a push updates its refs"),
        new("prepare-commit-msg", "Before the commit message editor opens"),
        new("proc-receive", "In a remote, to handle the refs a push sends for review"),
        new("push-to-checkout", "In a remote, when a push updates its checked-out branch"),
        new("reference-transaction", "When refs are updated"),
        new("sendemail-validate", "Before git send-email sends each patch"),
        new("update", "In a remote, before a push updates each ref"),
    ];

    /// <summary>
    /// Finds a hook by its name.
    /// </summary>
    /// <returns>The hook, or <see langword="null"/> if git has no hook of that name.</returns>
    public static GitHookKind? Find(string name) => All.FirstOrDefault(kind => kind.Name == name);
}
