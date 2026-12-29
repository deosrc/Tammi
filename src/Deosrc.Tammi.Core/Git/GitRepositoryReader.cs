using System.Runtime.InteropServices;
using LibGit2Sharp;

namespace Deosrc.Tammi.Core.Git;

/// <summary>
/// Reads repository status and history with LibGit2Sharp.
/// </summary>
public sealed class GitRepositoryReader : IGitRepositoryReader
{
    // Git's own shortest abbreviation of a commit id. Fewer digits would match too many commits to mean one.
    private const int MinSearchShaLength = 4;

    private static readonly Lazy<GitLibraryVersion> s_libraryVersion = new(ReadLibraryVersion);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int LibGit2VersionFunction(out int major, out int minor, out int revision);

    /// <inheritdoc />
    public GitLibraryVersion LibraryVersion => s_libraryVersion.Value;

    /// <inheritdoc />
    public RepositoryStatus ReadStatus(string path, string? mergeTarget = null)
    {
        using Repository repository = Open(path);
        return ReadStatus(repository) with { CommitsOnBranch = CountCommitsOnBranch(repository, mergeTarget) };
    }

    /// <inheritdoc />
    public IReadOnlyList<CommitInfo> ReadHistory(string path, HistoryOptions? options = null)
    {
        options ??= new HistoryOptions();
        using IGitHistoryCursor cursor = OpenHistory(path, options);
        return cursor.ReadNext(options.MaxCount ?? int.MaxValue);
    }

    /// <inheritdoc />
    public IGitHistoryCursor OpenHistory(string path, HistoryOptions? options = null)
    {
        options ??= new HistoryOptions();
        Repository repository = Open(path);
        try
        {
            return new GitHistoryCursor(repository, FindStartingPoints(repository, options));
        }
        catch
        {
            repository.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public GitSearchResult SearchHistory(string path, string query, HistoryOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        options ??= new HistoryOptions();
        query = query.Trim();
        if (query.Length == 0)
        {
            return GitSearchResult.None;
        }

        using Repository repository = Open(path);
        var named = new List<(string Name, string Sha)>();
        foreach (Branch branch in repository.Branches)
        {
            if (branch.Reference is DirectReference && branch.Tip is { } tip)
            {
                named.Add((branch.FriendlyName, tip.Sha));
            }
        }

        foreach (Tag tag in repository.Tags)
        {
            if (tag.PeeledTarget is Commit target)
            {
                named.Add((tag.FriendlyName, target.Sha));
            }
        }

        // What the query names exactly.
        HashSet<string> exact = [.. named.Where(reference => reference.Name == query).Select(reference => reference.Sha)];
        bool isHex = query.All(char.IsAsciiHexDigit);
        if (isHex && query.Length == 40 && repository.Lookup<Commit>(query) is { } commit)
        {
            exact.Add(commit.Sha);
        }

        HashSet<string> partlyNamed =
        [
            .. named.Where(reference => reference.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Select(reference => reference.Sha),
        ];
        bool isShaPrefix = isHex && query.Length >= MinSearchShaLength;
        bool Matches(Commit candidate) =>
            partlyNamed.Contains(candidate.Sha)
            || (isShaPrefix && candidate.Sha.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            || candidate.Message.Contains(query, StringComparison.OrdinalIgnoreCase);

        var (found, matched) = Search(repository, FindStartingPoints(repository, options), exact, Matches, cancellationToken);
        if (found.Count > 0)
        {
            return new GitSearchResult(found, false);
        }

        // Nothing here, or what's named is elsewhere: look everywhere.
        if (!options.AllRefs && (exact.Count > 0 || matched.Count == 0))
        {
            var everything = options with { AllRefs = true };
            var (foundAnywhere, matchedAnywhere) = Search(repository, FindStartingPoints(repository, everything), exact, Matches, cancellationToken);
            if (foundAnywhere.Count > 0)
            {
                return new GitSearchResult(foundAnywhere, true);
            }

            if (matched.Count == 0)
            {
                return new GitSearchResult(matchedAnywhere, matchedAnywhere.Count > 0);
            }
        }

        return new GitSearchResult(matched, false);
    }

    // The commits reachable from the starting points that are named exactly, and those that match, in history order.
    private static (List<string> Exact, List<string> Matched) Search(
        Repository repository,
        Commit[] startingPoints,
        HashSet<string> exact,
        Func<Commit, bool> matches,
        CancellationToken cancellationToken)
    {
        var found = new List<string>();
        var matched = new List<string>();
        if (startingPoints.Length == 0)
        {
            return (found, matched);
        }

        foreach (Commit commit in GitHistoryCursor.Walk(repository, startingPoints))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (exact.Contains(commit.Sha))
            {
                found.Add(commit.Sha);
                if (found.Count == exact.Count)
                {
                    break;
                }
            }
            else if (matches(commit))
            {
                matched.Add(commit.Sha);
            }
        }

        return (found, matched);
    }

    /// <inheritdoc />
    public GitRefs ReadRefs(string path)
    {
        using Repository repository = Open(path);
        var references = new List<GitReference>();
        foreach (Branch branch in repository.Branches)
        {
            // Symbolic references such as origin/HEAD only repeat another branch.
            if (branch.Reference is DirectReference && branch.Tip is { } tip)
            {
                references.Add(new GitReference(
                    branch.FriendlyName,
                    branch.IsRemote ? GitReferenceKind.RemoteBranch : GitReferenceKind.LocalBranch,
                    tip.Sha));
            }
        }

        foreach (Tag tag in repository.Tags)
        {
            if (tag.PeeledTarget is Commit commit)
            {
                references.Add(new GitReference(tag.FriendlyName, GitReferenceKind.Tag, commit.Sha));
            }
        }

        return new GitRefs
        {
            HeadSha = repository.Head.Tip?.Sha,
            HeadBranch = repository.Info.IsHeadDetached || repository.Head.Tip is null
                ? null
                : repository.Head.FriendlyName,
            References = references
                .OrderBy(reference => reference.Kind)
                .ThenBy(reference => reference.Name, StringComparer.Ordinal)
                .ToArray(),
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<CommitFileChange> ReadCommitChanges(string path, string sha)
    {
        using Repository repository = Open(path);
        Commit commit = repository.Lookup<Commit>(sha)
            ?? throw new GitException($"There's no commit {sha} in '{path}'.");

        Tree? parentTree = commit.Parents.FirstOrDefault()?.Tree;
        TreeChanges changes = repository.Diff.Compare<TreeChanges>(
            parentTree,
            commit.Tree,
            new CompareOptions { Similarity = SimilarityOptions.Renames });

        IEnumerable<CommitFileChange> tracked = changes
            .Where(change => change.Status != ChangeKind.Unmodified)
            .Select(change => new CommitFileChange(
                change.Path,
                CommitChangeKind(change.Status),
                change.Status == ChangeKind.Renamed ? change.OldPath : null));

        // A stash keeps its new files in a commit of their own, which git makes its third parent.
        IEnumerable<CommitFileChange> untracked = UntrackedTreeOf(commit) is { } untrackedTree
            ? repository.Diff.Compare<TreeChanges>(null, untrackedTree)
                .Select(change => new CommitFileChange(change.Path, FileChangeKind.Added, null))
            : [];

        return [.. tracked.Concat(untracked).OrderBy(change => change.Path, StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public FileDiff ReadDiff(string path, GitDiffSource source, string file, string? oldPath = null, string? sha = null, int contextLines = GitDiffOptions.DefaultContextLines)
    {
        using Repository repository = Open(path);
        if (ReadSubmoduleDiff(repository, source, file, sha) is { } submoduleDiff)
        {
            return submoduleDiff;
        }

        string[] paths = oldPath is null ? [file] : [file, oldPath];
        var options = new CompareOptions { Similarity = SimilarityOptions.Renames, ContextLines = Math.Clamp(contextLines, 0, GitDiffOptions.MaxContextLines) };

        Patch patch;
        switch (source)
        {
            case GitDiffSource.Commit:
                Commit commit = repository.Lookup<Commit>(sha)
                    ?? throw new GitException($"There's no commit {sha} in '{path}'.");
                patch = repository.Diff.Compare<Patch>(commit.Parents.FirstOrDefault()?.Tree, commit.Tree, paths, options);
                if (!patch.Any() && UntrackedTreeOf(commit) is { } untrackedTree)
                {
                    // A new file in a stash.
                    patch = repository.Diff.Compare<Patch>(null, untrackedTree, paths, options);
                }

                break;
            case GitDiffSource.Staged:
                patch = repository.Diff.Compare<Patch>(repository.Head.Tip?.Tree, DiffTargets.Index, paths, null, options);
                break;
            default:
                patch = repository.Diff.Compare<Patch>(paths, includeUntracked: true, null, options);
                break;
        }

        if (source == GitDiffSource.Unstaged
            && oldPath is not null
            && ReadUnstagedRenameDiff(repository, file, oldPath, options) is { } renameDiff)
        {
            return renameDiff;
        }

        PatchEntryChanges? entry = patch.FirstOrDefault(change => change.Path == file) ?? patch.FirstOrDefault();
        if (entry is null)
        {
            return FileDiff.Empty(file);
        }

        string? renamedFrom = entry.Status == ChangeKind.Renamed ? entry.OldPath : null;
        if (entry.IsBinaryComparison)
        {
            return new FileDiff(entry.Path, renamedFrom, [], IsBinary: true);
        }

        (IReadOnlyList<DiffHunk> hunks, bool truncated) = FileDiffParser.Parse(entry.Patch);
        return new FileDiff(entry.Path, renamedFrom, hunks, IsTruncated: truncated);
    }

    /// <inheritdoc />
    public FileVersions ReadVersions(string path, GitDiffSource source, string file, string? oldPath = null, string? sha = null)
    {
        using Repository repository = Open(path);
        string from = oldPath ?? file;
        Blob? oldBlob;
        Blob? newBlob;
        switch (source)
        {
            case GitDiffSource.Commit:
                Commit commit = repository.Lookup<Commit>(sha)
                    ?? throw new GitException($"There's no commit {sha} in '{path}'.");
                oldBlob = BlobAt(commit.Parents.FirstOrDefault()?.Tree, from);
                // A new file in a stash is only in the stash's tree of new files.
                newBlob = BlobAt(commit.Tree, file) ?? (oldBlob is null ? BlobAt(UntrackedTreeOf(commit), file) : null);
                break;
            case GitDiffSource.Staged:
                oldBlob = BlobAt(repository.Head.Tip?.Tree, from);
                newBlob = BlobAt(repository, repository.Index[file]);
                break;
            case GitDiffSource.Unstaged:
                oldBlob = BlobAt(repository, repository.Index[from]);
                var onDisk = new FileInfo(System.IO.Path.Combine(repository.Info.WorkingDirectory, file));
                if (onDisk.LinkTarget is null && onDisk.Exists && onDisk.Length > FileVersions.MaxBytes)
                {
                    return new FileVersions("", "", IsTooLarge: true);
                }

                // Stored as git would store it, so line ending conversion isn't seen as a change.
                newBlob = onDisk.LinkTarget is not null || onDisk.Exists
                    ? repository.ObjectDatabase.CreateBlob(file)
                    : null;
                break;
            case GitDiffSource.ConflictOurs or GitDiffSource.ConflictTheirs:
                Conflict? conflict = repository.Index.Conflicts[file];
                oldBlob = BlobAt(repository, conflict?.Ancestor);
                newBlob = BlobAt(repository, source == GitDiffSource.ConflictOurs ? conflict?.Ours : conflict?.Theirs);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(source), source, "Each side of a conflict is read by itself.");
        }

        return oldBlob?.Size > FileVersions.MaxBytes || newBlob?.Size > FileVersions.MaxBytes
            ? new FileVersions("", "", IsTooLarge: true)
            : new FileVersions(oldBlob?.GetContentText() ?? "", newBlob?.GetContentText() ?? "");
    }

    private static Blob? BlobAt(Tree? tree, string file) => tree?[file]?.Target as Blob;

    private static Blob? BlobAt(Repository repository, IndexEntry? entry) =>
        entry is null || entry.Mode == Mode.GitLink ? null : repository.Lookup<Blob>(entry.Id);

    /// <inheritdoc />
    public IReadOnlyList<GitRemote> ReadRemotes(string path)
    {
        using Repository repository = Open(path);
        return repository.Network.Remotes
            .Select(remote => new GitRemote(
                remote.Name,
                remote.Url,
                remote.PushUrl is { } pushUrl && pushUrl != remote.Url ? pushUrl : null))
            .OrderBy(remote => remote.Name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Says why Tammi can't read the repository at <paramref name="path"/>, when it's in a format libgit2 doesn't
    /// support.
    /// </summary>
    /// <returns>
    /// What's wrong with it, or <see langword="null"/> if its format is supported. Other problems with opening it
    /// aren't looked for.
    /// </returns>
    public static string? CheckFormat(string path)
    {
        try
        {
            using Repository repository = Open(path);
        }
        catch (GitSha256NotSupportedException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is GitException or LibGit2SharpException)
        {
            // Not a matter of its format, so it's left to whatever reads the repository to report.
        }

        return null;
    }

    private static Repository Open(string path)
    {
        try
        {
            return new Repository(path);
        }
        catch (RepositoryNotFoundException ex)
        {
            throw new GitRepositoryNotFoundException(path, ex);
        }
        catch (LibGit2SharpException ex) when (ex.Message.Contains("unknown object format 'sha256'", StringComparison.Ordinal))
        {
            // libgit2 gives this no error code of its own, so it's known by its message.
            throw new GitSha256NotSupportedException(path, ex);
        }
    }

    private static RepositoryStatus ReadStatus(Repository repository)
    {
        Branch head = repository.Head;
        bool detached = repository.Info.IsHeadDetached;
        Branch? upstream = detached ? null : TrackedBranchOf(head);
        BranchTrackingDetails? tracking = upstream?.Tip is null ? null : head.TrackingDetails;

        return new RepositoryStatus
        {
            Path = Normalise(repository.Info.WorkingDirectory),
            Branch = detached ? null : head.FriendlyName,
            HeadSha = head.Tip?.Sha,
            Upstream = upstream?.FriendlyName,
            AheadBy = tracking?.AheadBy,
            BehindBy = tracking?.BehindBy,
            UnpushedCommitCount = CountUnpushedCommits(repository),
            Changes = ReadChanges(repository),
            Submodules = ReadSubmodules(repository),
        };
    }

    /// <summary>
    /// The branch's upstream, or <see langword="null"/> when it has none or git can't resolve it, e.g. when its remote
    /// is a URL rather than a configured remote, as <c>git push -u &lt;url&gt;</c> leaves it. Libgit2 throws for that,
    /// though git itself only stops showing an upstream.
    /// </summary>
    private static Branch? TrackedBranchOf(Branch? branch)
    {
        try
        {
            return branch?.TrackedBranch;
        }
        catch (LibGit2SharpException)
        {
            return null;
        }
    }

    private static int? CountCommitsOnBranch(Repository repository, string? mergeTarget)
    {
        Commit? tip = repository.Head.Tip;
        if (tip is null || string.IsNullOrEmpty(mergeTarget))
        {
            return null;
        }

        Commit? target;
        try
        {
            target = repository.Lookup<Commit>(mergeTarget);
        }
        catch (LibGit2SharpException)
        {
            return null;
        }

        if (target is null)
        {
            return null;
        }

        return repository.Commits.QueryBy(new CommitFilter
        {
            IncludeReachableFrom = tip,
            ExcludeReachableFrom = target,
        }).Count();
    }

    private static int CountUnpushedCommits(Repository repository)
    {
        Commit? tip = repository.Head.Tip;
        if (tip is null)
        {
            return 0;
        }

        Commit[] remoteTips = repository.Branches
            .Where(branch => branch.IsRemote)
            .Select(branch => branch.Tip)
            .OfType<Commit>()
            .Distinct()
            .ToArray();

        // Without remotes there's nowhere to push to, so nothing counts as unpushed.
        if (remoteTips.Length == 0)
        {
            return 0;
        }

        return repository.Commits.QueryBy(new CommitFilter
        {
            IncludeReachableFrom = tip,
            ExcludeReachableFrom = remoteTips,
        }).Count();
    }

    /// <summary>
    /// The tree of the new files in a stash, or null for any other commit. Git writes them as a commit that's the stash's
    /// third parent, with a message that starts "untracked files on".
    /// </summary>
    private static Tree? UntrackedTreeOf(Commit commit)
    {
        Commit? third = commit.Parents.Skip(2).FirstOrDefault();
        return third is not null && third.Message.StartsWith("untracked files on", StringComparison.Ordinal)
            ? third.Tree
            : null;
    }

    /// <summary>
    /// The diff of a file renamed in the working directory: git sees the old file as deleted and the new one as new, so
    /// the changes are found by comparing the old file, as it is in the index, with the new one. Null if either isn't
    /// there.
    /// </summary>
    private static FileDiff? ReadUnstagedRenameDiff(Repository repository, string file, string oldPath, CompareOptions options)
    {
        string fullPath = System.IO.Path.Combine(repository.Info.WorkingDirectory, file);
        if (repository.Index[oldPath] is not { Mode: not Mode.GitLink } indexed
            || repository.Lookup<Blob>(indexed.Id) is not { } oldBlob
            || !File.Exists(fullPath))
        {
            return null;
        }

        Blob newBlob = repository.ObjectDatabase.CreateBlob(fullPath);
        ContentChanges changes = repository.Diff.Compare(oldBlob, newBlob, options);
        if (changes.IsBinaryComparison)
        {
            return new FileDiff(file, oldPath, [], IsBinary: true);
        }

        (IReadOnlyList<DiffHunk> hunks, bool truncated) = FileDiffParser.Parse(changes.Patch);
        return new FileDiff(file, oldPath, hunks, IsTruncated: truncated);
    }

    /// <summary>
    /// The diff of a submodule is the change to the commit recorded for it, as git shows it, or null if the path isn't
    /// a submodule in the states compared.
    /// </summary>
    private static FileDiff? ReadSubmoduleDiff(Repository repository, GitDiffSource source, string file, string? sha)
    {
        static string? CommitOf(TreeEntry? entry) =>
            entry?.TargetType == TreeEntryTargetType.GitLink ? entry.Target.Sha : null;

        string? oldCommit;
        string? newCommit;
        switch (source)
        {
            case GitDiffSource.Commit:
                Commit commit = repository.Lookup<Commit>(sha)
                    ?? throw new GitException($"There's no commit {sha} in '{repository.Info.WorkingDirectory}'.");
                oldCommit = CommitOf(commit.Parents.FirstOrDefault()?.Tree[file]);
                newCommit = CommitOf(commit.Tree[file]);
                break;
            case GitDiffSource.Staged:
                oldCommit = CommitOf(repository.Head.Tip?.Tree[file]);
                newCommit = repository.Index[file] is { Mode: Mode.GitLink } staged ? staged.Id.Sha : null;
                break;
            default:
                oldCommit = repository.Index[file] is { Mode: Mode.GitLink } indexed ? indexed.Id.Sha : null;
                newCommit = repository.Submodules.FirstOrDefault(submodule => submodule.Path == file)?.WorkDirCommitId?.Sha;
                break;
        }

        if (oldCommit is null && newCommit is null)
        {
            return null;
        }

        var lines = new List<DiffLine>();
        if (oldCommit is not null)
        {
            lines.Add(new DiffLine(DiffLineKind.Removed, $"Subproject commit {oldCommit}", 1, null));
        }

        if (newCommit is not null)
        {
            lines.Add(new DiffLine(DiffLineKind.Added, $"Subproject commit {newCommit}", null, 1));
        }

        return new FileDiff(file, null, [new DiffHunk($"@@ Submodule {file} @@", lines)]);
    }

    private static FileChange[] ReadChanges(Repository repository)
    {
        LibGit2Sharp.RepositoryStatus status = repository.RetrieveStatus(new StatusOptions
        {
            IncludeUntracked = true,
            RecurseUntrackedDirs = true,
            IncludeIgnored = false,
            ExcludeSubmodules = true,
            DetectRenamesInIndex = true,
            DetectRenamesInWorkDir = true,
        });

        return status
            .Where(entry => entry.State is not (FileStatus.Unaltered or FileStatus.Ignored))
            .Select(entry => new FileChange(
                entry.FilePath,
                StagedChange(entry.State),
                UnstagedChange(entry.State),
                entry.HeadToIndexRenameDetails?.OldFilePath ?? entry.IndexToWorkDirRenameDetails?.OldFilePath))
            .OrderBy(change => change.Path, StringComparer.Ordinal)
            .ToArray();
    }

    private static FileChangeKind CommitChangeKind(ChangeKind kind) => kind switch
    {
        ChangeKind.Added or ChangeKind.Copied => FileChangeKind.Added,
        ChangeKind.Deleted => FileChangeKind.Deleted,
        ChangeKind.Renamed => FileChangeKind.Renamed,
        ChangeKind.TypeChanged => FileChangeKind.TypeChanged,
        ChangeKind.Conflicted => FileChangeKind.Conflicted,
        _ => FileChangeKind.Modified,
    };

    private static FileChangeKind StagedChange(FileStatus state) => state switch
    {
        _ when state.HasFlag(FileStatus.Conflicted) => FileChangeKind.Conflicted,
        _ when state.HasFlag(FileStatus.NewInIndex) => FileChangeKind.Added,
        _ when state.HasFlag(FileStatus.ModifiedInIndex) => FileChangeKind.Modified,
        _ when state.HasFlag(FileStatus.DeletedFromIndex) => FileChangeKind.Deleted,
        _ when state.HasFlag(FileStatus.RenamedInIndex) => FileChangeKind.Renamed,
        _ when state.HasFlag(FileStatus.TypeChangeInIndex) => FileChangeKind.TypeChanged,
        _ => FileChangeKind.None,
    };

    private static FileChangeKind UnstagedChange(FileStatus state) => state switch
    {
        _ when state.HasFlag(FileStatus.Conflicted) => FileChangeKind.Conflicted,
        _ when state.HasFlag(FileStatus.NewInWorkdir) => FileChangeKind.Untracked,
        _ when state.HasFlag(FileStatus.ModifiedInWorkdir) => FileChangeKind.Modified,
        _ when state.HasFlag(FileStatus.DeletedFromWorkdir) => FileChangeKind.Deleted,
        _ when state.HasFlag(FileStatus.RenamedInWorkdir) => FileChangeKind.Renamed,
        _ when state.HasFlag(FileStatus.TypeChangeInWorkdir) => FileChangeKind.TypeChanged,
        _ => FileChangeKind.None,
    };

    private static SubmoduleStatus[] ReadSubmodules(Repository repository)
    {
        string root = repository.Info.WorkingDirectory;
        return repository.Submodules
            .Select(submodule => new SubmoduleStatus(
                submodule.Name,
                submodule.Path,
                CommitChange(submodule.RetrieveStatus()),
                ReadSubmoduleRepositoryStatus(Path.Combine(root, submodule.Path))))
            .OrderBy(submodule => submodule.Path, StringComparer.Ordinal)
            .ToArray();
    }

    private static SubmoduleCommitChange CommitChange(LibGit2Sharp.SubmoduleStatus status)
    {
        var change = SubmoduleCommitChange.None;
        if ((status & (LibGit2Sharp.SubmoduleStatus.IndexAdded
                | LibGit2Sharp.SubmoduleStatus.IndexDeleted
                | LibGit2Sharp.SubmoduleStatus.IndexModified)) != 0)
        {
            change |= SubmoduleCommitChange.Staged;
        }

        if ((status & (LibGit2Sharp.SubmoduleStatus.WorkDirAdded
                | LibGit2Sharp.SubmoduleStatus.WorkDirDeleted
                | LibGit2Sharp.SubmoduleStatus.WorkDirModified)) != 0)
        {
            change |= SubmoduleCommitChange.Unstaged;
        }

        return change;
    }

    private static RepositoryStatus? ReadSubmoduleRepositoryStatus(string path)
    {
        // An uninitialised submodule is an empty folder (or missing). IsValid doesn't search parent folders, so it
        // won't find the parent repository instead.
        if (!Directory.Exists(path) || !Repository.IsValid(path))
        {
            return null;
        }

        using var submoduleRepository = new Repository(path);
        return ReadStatus(submoduleRepository);
    }

    private static Commit[] FindStartingPoints(Repository repository, HistoryOptions options)
    {
        if (options.AllRefs)
        {
            // The stash isn't history: its commits (the stash, its index and its new files, which has no parent) are
            // shown as a stash instead.
            return repository.Refs
                .Where(reference => reference.CanonicalName != "refs/stash")
                .Select(reference => reference.ResolveToDirectReference()?.Target)
                .OfType<Commit>()
                .Concat(repository.Tags.Select(tag => tag.PeeledTarget).OfType<Commit>())
                .Distinct()
                .ToArray();
        }

        IReadOnlyList<string> names = options.StartingPoints.Count == 0 ? ["HEAD"] : options.StartingPoints;
        var commits = new List<Commit>();
        foreach (string name in names)
        {
            if (Resolve(repository, name) is { } commit)
            {
                commits.Add(commit);
            }

            if (options.IncludeUpstreams && TrackedBranchOf(FindLocalBranch(repository, name))?.Tip is { } upstream)
            {
                commits.Add(upstream);
            }
        }

        return commits.Distinct().ToArray();
    }

    private static Commit? Resolve(Repository repository, string name)
    {
        try
        {
            return repository.Lookup(name)?.Peel<Commit>();
        }
        catch (Exception ex) when (ex is LibGit2SharpException or ArgumentException)
        {
            // Not something git can resolve to a commit, e.g. an invalid name or a tag of a tree.
            return null;
        }
    }

    /// <summary>
    /// The local branch a starting point names: HEAD's branch (unless it's detached), or a local branch by name.
    /// </summary>
    private static Branch? FindLocalBranch(Repository repository, string name)
    {
        if (name == "HEAD")
        {
            return repository.Info.IsHeadDetached ? null : repository.Head;
        }

        Branch? branch = repository.Branches[name];
        return branch is { IsRemote: false } ? branch : null;
    }

    internal static CommitInfo ToCommitInfo(Commit commit) => new(
        commit.Sha,
        commit.Parents.Select(parent => parent.Sha).ToArray(),
        ToSignature(commit.Author),
        ToSignature(commit.Committer),
        commit.MessageShort,
        commit.Message);

    private static CommitSignature ToSignature(Signature signature) =>
        new(signature.Name, signature.Email, signature.When);

    private static string Normalise(string workingDirectory) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(workingDirectory));

    private static GitLibraryVersion ReadLibraryVersion()
    {
        LibGit2Sharp.Version version = GlobalSettings.Version;
        string libGit2SharpVersion = version.InformationalVersion.Split('+')[0];

        // The native library is named after the first 7 characters of the libgit2 commit.
        string commit = version.LibGit2CommitSha[..Math.Min(7, version.LibGit2CommitSha.Length)];
        return new GitLibraryVersion(libGit2SharpVersion, ReadLibGit2Version(commit), commit);
    }

    /// <summary>
    /// Asks the native library for its version. LibGit2Sharp doesn't expose it, only the commit it was built from.
    /// </summary>
    /// <param name="commitShortSha">Names the native library, e.g. <c>git2-5853918</c>.</param>
    private static string? ReadLibGit2Version(string commitShortSha)
    {
        // Load it the way LibGit2Sharp does, so this finds the same file.
        if (!NativeLibrary.TryLoad($"git2-{commitShortSha}", typeof(Repository).Assembly, null, out IntPtr library)
            || !NativeLibrary.TryGetExport(library, "git_libgit2_version", out IntPtr export))
        {
            return null;
        }

        var getVersion = Marshal.GetDelegateForFunctionPointer<LibGit2VersionFunction>(export);
        return getVersion(out int major, out int minor, out int revision) == 0
            ? $"{major}.{minor}.{revision}"
            : null;
    }
}
