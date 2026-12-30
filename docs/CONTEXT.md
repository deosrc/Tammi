# Tammi: Product Context

> Living document. This is the source of truth for what Tammi is and the words we use for it.
> Update it as decisions are made. Unresolved items live under [Open Questions](#open-questions).

## Purpose

Tammi is a **software development workspace management tool** with a **task-first** approach.

The developer starts from the work to be done (one or more tasks), not from a repository. Tammi
then builds a workspace around those tasks: a named folder holding the relevant git repositories,
with a view of their git state, AI agents working on the tasks, and shortcuts into other tools.

## Principles

- **Tammi never requires changes to repositories.** It works without adding files, config or commits
  to any repository. Its own files live in the workspace's `.tammi/` folder and in app data. A repository can
  choose to define its own tools (see [Repository tools](#tools)), but needn't. Tammi changes a repository's
  [local hooks](#git) only when the user edits them.
- **Tammi only reads from integrations**, except that it adds SSH keys to an account when the user asks and the
  token allows it.

## Glossary

| Term | Meaning |
|------|---------|
| **Task** | A unit of work from an integration (e.g. a GitHub issue or JIRA ticket). Tammi doesn't support manually defined tasks: a workspace without tasks is described by its name. |
| **Task Source** | The integration a task comes from. |
| **Task Status** | A task's status as its source names it (e.g. `Open` or `In Review`), with a **status category**: to do, in progress or done. JIRA puts every status, including a site's own, in a category; sources with fixed statuses map theirs to the nearest one. |
| **Workspace** | A named collection of tasks and repositories in a folder on disk. It is the main unit of work in Tammi. Its name is free text, separate from its folder's name, and can be changed after it's created. |
| **Summary Note** | A note of one line about a workspace, shown on its card on Home (see [Workspace notes](#workspace-view-tab)). |
| **Detail Note** | A longer note about a workspace, in markdown, shown on its dashboard. |
| **Workspace Folder** | The workspace's location on disk: `<parent folder>/<folder name>`. |
| **Orphaned Workspace** | A folder in the default workspaces folder that Tammi doesn't know, e.g. left by a workspace removed from the list (see [Orphaned Workspaces](#orphaned-workspaces-tab)). |
| **Repository** | A git repository that can be added to a workspace. |
| **Repository Catalogue** | The app-level list of known repositories, collected from all repository sources. |
| **Repository Source** | Where catalogue entries come from: an integration (e.g. GitHub), a local repository added manually, or a **Monitored Folder**. |
| **Monitored Folder** | A local folder (where repositories are usually cloned) that Tammi scans for git repositories. |
| **Local Repository** | A catalogue repository with a clone on disk, outside any workspace. Workspaces create their worktrees from it. |
| **Remote-only Repository** | A catalogue repository known only through an integration, with no clone on disk yet. It's cloned to add it to a workspace: outside the workspace, which makes it a Local Repository, or into the Workspace Folder for a one-off change. |
| **Workspace Worktree** | A `git worktree` of a Local Repository, created inside the Workspace Folder. This is how a repository is included in a workspace. |
| **Git Graph** | A repository's (or submodule's) commits drawn as lanes, with their branches and tags, shown as a main area tab in the Workspace View. |
| **Repositories Tab** | The fixed tab next to Home. It lists the Repository Catalogue, each repository once, with the integration(s) it's part of (none for a clone no integration lists). A Local Repository has its git state (branch, changes, ahead, behind and workspace count) and opens its Git Graph in a tab without a workspace. That graph always shows everything, so it has no workspace branch toggle. Remote-only Repositories are listed too, marked as remote, when the **Also show remote-only** switch beside the name filter is on (it's off by default, and adds them rather than showing only them): they have no git state and don't open a Git Graph, but each has a **Clone…** button (see [Cloning a Remote-only Repository](#repositories-on-disk)). Integrations whose repositories couldn't be read are listed above the table. While anything is still being gathered, a progress bar shows under the header, and rows appear as they're found: the Local Repositories once the local sources are scanned, each git state as it's read, and integration details and Remote-only Repositories as each integration is read. |
| **Pull Request** | A request, on the service hosting a repository (e.g. a GitHub pull request), to merge a branch into another. It's a draft, open, merged or closed (declined), and its checks (e.g. CI builds) passed, are in progress or failed. Tammi shows those from each workspace branch. |
| **Integration** | A connection to an external service (Bitbucket, GitHub, JIRA, …). It can provide tasks, repositories or both. |
| **Agent** | An AI coding agent session that runs in the context of a workspace. It can be started, interacted with and stopped. |
| **Agent Definition** | A configured agent CLI (e.g. Claude Code) that Tammi can start: name, command, arguments, how to pass the initial prompt, and how to resume a session. |
| **Agent Session** | One conversation with an agent. Tammi records it so it can be resumed after a restart, with the agent's own resume command. |
| **Supported Agent** | An agent CLI that Tammi knows how to start, with a built-in Agent Definition (e.g. Claude Code). It's always offered and isn't configured by the user. |
| **Custom Agent** | An agent CLI the user sets up with their own Agent Definition (e.g. Codex CLI or Gemini CLI). |
| **Tools** | Actions that open the workspace or a repository in a tool (IDE, terminal, file manager, …). |
| **Repository Tool** | A command a repository defines for itself in its `.tammi/tools.jsonc` (e.g. to build or run it), offered as a tool when the repository is in a workspace. |
| **Visualiser** | A separate window that draws every workspace as a ball of animated plasma, grouped by source, with its agents orbiting it, so the status of everything can be seen at a glance. See [Visualiser](#visualiser-window). |

## Core Flow: Creating a Workspace

1. **Choose tasks.** The user picks tasks first, because they drive the rest of the setup.
   - Tasks come from integrations (GitHub, JIRA).
   - Tasks are optional. A workspace with no tasks is described by its name alone.
   - One workspace can mix tasks from any sources.
   - Tammi only reads tasks from integrations. It doesn't write back status changes or PR links yet.
   - The task list can be changed after the workspace is created.
   - **Finding tasks.** One search box covers every connected Task Source at once, and the results are combined,
     most recently updated first. What the user enters decides what's searched:
     - **Nothing:** the tasks assigned to the user that are still to do: open GitHub issues that aren't In progress
       or In review, and JIRA issues whose status is in the To Do category (not in progress or done). Tasks already
       in a workspace are left out.
     - **A link or reference** to a task, e.g. an issue's URL, `owner/repo#42` or `ABC-123`: that task, from each
       source that recognises it. This is the only way to find public tasks outside the user's organisations. A link
       that no source recognises isn't searched.
     - **Any other text:** a search of the text of the tasks of the user and their organisations that aren't done:
       open GitHub issues, and JIRA issues whose status isn't in the Done category (see
       [Integrations](#integrations)). Tasks already in a workspace are found too, and marked with its name.
   - Each task found, and each chosen task, shows its Task Status as a chip coloured by its category, as in the
     Workspace View's Tasks section, so tasks in different statuses can be told apart.
   - Search starts when the user stops typing. A source that fails doesn't stop the others: its error is shown
     with their results.
   - Tasks chosen from several searches and sources are kept together in one list.
2. **Name and locate the workspace.** The workspace has a **name** and a **folder name**, which are set separately.
   - **Name:** shown on Home and the workspace's tab. It's free text: anything but blank, without line breaks or other
     control characters. Surrounding spaces are removed. It can be changed later (see
     [Workspace View](#workspace-view-tab)).
   - When exactly one task is selected, the name defaults to the **Suggested workspace name** template from the
     General settings, filled in from the task. Its placeholders are `{TaskReference}` (e.g. `api#42` or `ABC-123`),
     `{TaskKey}` (e.g. `acme/api#42`), `{TaskTitle}`, `{RepositoryOwner}` and `{RepositoryName}` (e.g. `acme` and
     `api`, only for tasks that belong to a repository, such as GitHub issues). They're matched ignoring case, other
     text in braces is left as it is, and runs of spaces and line breaks become one space. The default is
     `{TaskReference} {TaskTitle}`, so `JIRA-123` "Add some feature" suggests `JIRA-123 Add some feature`.
   - When the template can't be filled in (no tasks or several, a placeholder the task has no value for, or a blank
     template), the name follows the folder name instead.
   - **Folder name:** the Workspace Folder's name. It must be a folder name that's valid on every platform: no
     `/ \ : * ? " < > |` or control characters, not `.` or `..`, no trailing full stop, not a name Windows reserves
     (e.g. `CON` or `NUL`), and at most 255 bytes. Surrounding spaces are removed.
   - When exactly one task is selected, the folder name defaults to one made from the task, in the **Suggested folder
     name** format from the General settings. Otherwise it's made from the name the user entered, in the same format,
     or the user enters it.
   - Until the user edits them, the name and folder name follow what they're made from; clearing one makes it follow
     again the next time that changes. Only one follows the other at a time: the folder name follows the name only
     when the user entered the name, and the name follows the folder name only when it can't be suggested from the
     task.
   - The suggested folder name is the task's title, after its reference unless that's turned off. A GitHub issue's
     reference is its repository and number (`acme/api#42` gives `api#42`), and a JIRA issue's is its key. The format
     sets:
     - **Separator:** hyphens (the default) or underscores between words, leaving out punctuation (apostrophes are
       dropped, so "don't" stays one word), or spaces, keeping punctuation except characters a folder name can't have.
     - **Case:** lowercase (the default), uppercase, or as written.
     - **Task reference:** whether the name starts with it (the default).

     So by default, `JIRA-123` "Add some feature" suggests `jira-123-add-some-feature`. A folder name longer than 80
     characters is cut at a word, keeping the reference.
   - The parent folder defaults to the **Default Workspace Parent Folder** app setting. It must be a full path. It
     doesn't need to exist yet: it's created with the workspace.
   - The Workspace Folder must not already exist, as a folder or a file.
3. **Select repositories** from the Repository Catalogue. It lists the Local Repositories and the Remote-only
   Repositories together, in name order, each repository once. Remote-only Repositories are marked Remote. The filter
   matches a Local Repository's path, or a Remote-only Repository's owner and name.
   - **Local Repository:** Tammi creates a Workspace Worktree for it in the Workspace Folder.
   - **Remote-only Repository:** once it's chosen, the user picks one of two options for it. The workspace can't be
     created until they have.
     - **Clone outside the workspace:** the clone form of the Repositories Tab (see
       [Cloning a Remote-only Repository](#repositories-on-disk)) is shown in place of the repository step: a Monitored
       Folder (the first by default) or a folder the user browses to, the folder name, and SSH (the default) or HTTPS.
       The clone becomes a Local Repository, so other workspaces can reuse it. A clone outside the Monitored Folders is
       added as a manually added local repository. It then takes the Remote-only Repository's place among the chosen
       repositories, keeping the tasks it was chosen for and the folder name and branch the user entered, and Tammi
       creates its Workspace Worktree as normal. The clone is made straight away, not when the workspace is created, so
       it's kept if the workspace isn't created. It carries on if the user leaves the flow, and the form or the cloned
       repository is still shown when they come back.
     - **Clone into the workspace:** a full clone at `<Workspace Folder>/<folder name>`, for a one-off change. It has a
       folder name, SSH (the default) or HTTPS, a merge target and a branch, like a worktree. Its merge target is
       chosen from the remote's branches, which Tammi asks the remote for (`git ls-remote`), and defaults to the remote's
       default branch (e.g. `origin/main`). It belongs to that workspace only: it isn't added to the Repository
       Catalogue, and it's deleted with the workspace. The user can still choose to clone it outside the workspace
       instead.
   - **Task repositories are chosen automatically.** A task that belongs to a repository (e.g. a GitHub issue) chooses
     the Local Repository with a remote matching that repository's URL. URLs are compared by host and path, ignoring
     case, the scheme, the user, the port and a trailing `.git`, so HTTPS and SSH remotes both match. When several
     clones match (e.g. a clone of a fork with an `upstream` remote, and a clone of the repository itself), the one
     whose fetched remote matches is chosen.
     - It happens when the repository step opens, once for each task: a repository the user removes isn't chosen
       again. A repository that's already chosen isn't chosen twice.
     - Removing a task removes the repositories that were chosen only for it.
     - A task whose repository has no clone yet chooses its Remote-only Repository: the one with a clone URL matching
       the task's repository, compared in the same way. The user then chooses where to clone it.
   - Choosing a repository fetches it, to find the remote's default branch (see [Branches](#repositories-on-disk)).
     A repository that can't be fetched still offers the branches fetched before, and one with no remotes needs its
     merge target chosen.
   - A workspace can be created without repositories.
4. **Create the workspace.** Tammi checks everything first (the Workspace Folder is still free, the branch names are
   valid, each merge target exists, the folder names are valid and
   different, and each repository to clone into the workspace can be read from its remote, has the merge target as one
   of its branches and isn't cloned twice), so nothing is created or cloned when a check fails. It then creates the
   Workspace Folder (and its parent folders), fetches each repository again and creates its worktree and submodules,
   or clones it into the Workspace Folder and checks out its branch and submodules, and writes the metadata and index
   entry last, showing each step as it goes.
   - A repository that can't be fetched now is still created, from the last fetched base, with a warning.
   - A clone in the workspace checks out its branch as a worktree does: the remote's default branch as the clone has
     it, a branch that's only on the remote as a local branch that tracks it, and any other as a new branch from the
     merge target that doesn't track it.
   - If a step fails, or the user cancels (or leaves the page), Tammi removes everything it created: the worktrees,
     their new branches, the clones in the workspace, the Workspace Folder and any parent folders it created that are
     still empty. Anything it
     couldn't remove is listed. Since the metadata is written last, a workspace that's only partly created is never
     listed on Home.
   - Once it's created, Tammi starts the agent chosen in Settings → Agents for new workspaces (none by default), in
     the Workspace Folder. An agent that can't start (e.g. its CLI isn't installed) doesn't undo the workspace: why is
     listed with the warnings.
   - The new workspace then opens in a tab, on the agent started with it (or else its dashboard), unless there were
     warnings, which are shown first.

### Repositories on disk

```
<clone folder>/<repo>/              Local Repository (shared, outside any workspace)
<parent folder>/<folder name>/
    .tammi/                         Workspace metadata (tasks, repositories, branches, settings)
                                    and the workspace context file for agents
    <repo>/                         Workspace Worktree of <clone folder>/<repo>
    <another repo>/                 Workspace Worktree of another Local Repository
    <remote-only repo>/             Full clone of a Remote-only Repository, for this workspace only
```

Workspaces hold full clones only of Remote-only Repositories the user chose to clone into the workspace, for a one-off
change. Every other repository in a workspace is a worktree of a Local Repository, so several workspaces can work on
the same repository at once without cloning it again. A clone in a workspace isn't in the Repository Catalogue (the
catalogue's scan skips Workspace Folders), so the repository is still a Remote-only Repository, and it's deleted with
the workspace.

**Finding Local Repositories.** The catalogue's Local Repositories come from the Monitored Folders and the manually
added local repositories in the Repositories settings. A repository found by both, or in two overlapping Monitored Folders, is
listed once.
- A folder is a repository when it has a `.git` folder, or a `.git` file that doesn't belong to a linked worktree.
- Scanning a Monitored Folder looks up to 20 folders down. It doesn't look inside repositories (so submodules and
  repositories nested in another aren't listed on their own), and it skips linked worktrees, Workspace Folders, hidden
  folders and links to other folders.
- A manually added repository must be a repository's top folder, and not a worktree. It can't be in a Monitored
  Folder, because the scan already finds it.
- Adding a Monitored Folder that holds manually added repositories asks the user to confirm, then removes those
  repositories from the manually added ones.
- SHA-256 repositories aren't supported (see [Git](#git)). A scan leaves them out as repositories that can't be read,
  and they can't be added manually.
- Missing folders and repositories that can't be read are left out of the catalogue and shown on the Settings screen.
- The catalogue is scanned when it's first needed, when the user asks (Refresh on the Repositories Tab), when the
  Monitored Folders or manually added repositories change, when folders appear in or disappear from a Monitored
  Folder, and when integrations are added or removed. Only a Monitored Folder's own entries are watched, not its
  subfolders, so watching a large clone folder doesn't use up the platform's watch limits. A repository cloned deeper
  down is found by the next scan.

**Matching clones.** The catalogue also lists the repositories of each configured integration that provides them
(GitHub, Bitbucket). A local clone and an integration repository are the same catalogue entry when any of the clone's
remotes (fetch or push URL) matches one of the integration repository's clone URLs. URLs are compared by host and path,
ignoring case, the scheme, the user, the port and a trailing `.git`, so HTTPS and SSH forms match.
- Each entry is a **Local Repository** (it has a clone) or a **Remote-only Repository** (known only through an
  integration).
- A clone can match several integration repositories and still be one entry, with all of them: a clone of a fork with
  an `upstream` remote counts as a Local Repository for both the fork and the upstream repository, and a clone can
  match repositories of several integrations (e.g. github.com and a GitHub Enterprise Server).
- Two clones of the same repository are both Local Repositories of it. Integration repositories no clone matches are
  Remote-only Repositories, and the same repository listed by two integrations (the same clone URL) is one entry.
- An integration whose repositories can't be read (e.g. its token was rejected or the service can't be reached) is
  listed as a catalogue problem, and its repositories are left out. The Local Repositories are still listed.
- The integrations are read at each scan, while the local sources are scanned. The catalogue is shown as soon as the
  local sources are scanned, and again as each integration is read. While an integration is read again, its
  repositories from the last scan are kept, so they don't disappear and come back.

**Cloning a Remote-only Repository.** Each Remote-only Repository on the Repositories Tab has a **Clone…** button,
which shows the clone form in place of the list. The same form clones a Remote-only Repository outside the workspace
when a workspace is created or edited (see [Select repositories](#core-flow-creating-a-workspace)).
- **Parent folder:** one of the Monitored Folders (the first by default), or any folder the user browses to. It must be
  a full path, and needn't exist yet: it's created with the clone. With no Monitored Folders, the user browses to one.
- **Folder name:** the repository's name by default, checked as a Workspace Folder's name is.
- **URL:** SSH by default, or HTTPS, from the integration repository's clone URLs. An option the integration gives no
  URL for can't be chosen (so a repository with only an HTTPS URL defaults to it).
- Before cloning, the clone's folder (`<parent folder>/<folder name>`) must not already exist, as a folder or a file.
- The clone runs `git clone --progress`, showing git's progress lines, and can be cancelled. If it fails or is
  cancelled, the partial clone is removed, along with any parent folders created for it that are still empty. Anything
  that couldn't be removed is listed. A clone that finishes just as it's cancelled is removed too.
- A clone in a Monitored Folder is found by the catalogue's scan. A clone anywhere else is added to the manually added
  local repositories. Either way the catalogue is scanned again, so the entry becomes a Local Repository (still one
  entry), and the Repositories Tab says where it was cloned.
- The clone carries on if the user leaves the Repositories Tab, and its form or result is still shown when they come
  back.

**Moved or deleted Local Repositories.** Tammi detects when a Workspace Worktree's Local Repository
has been moved or deleted, and marks the workspace as broken on Home and in the Workspace View. It
offers to repair the worktree: either point it at the repository's new location (`git worktree repair`)
or clone the repository again. `git worktree repair` doesn't fix the worktree's submodules, whose links to their
git data are relative paths, so Tammi relinks them itself. Moving a Workspace Folder breaks its worktrees in the
same way, and is repaired the same way.

**Metadata.** Each workspace describes itself in `.tammi/workspace.json`: an ID that never changes, its name, its
tasks (source and key) and, for each repository, the worktree's folder name, the Local Repository's path, the branch
and the base it was created from. A clone in the workspace has the URL it was cloned from instead of a Local
Repository's path: its path is its folder in the Workspace Folder. It also has the Summary Note and Detail Note, when
there are any. The file doesn't hold the Workspace Folder's own path, so a moved workspace still
reads correctly. The app's data folder keeps only an index of known workspaces (`workspaces.json`: each one's ID,
name and folder), which Home uses to list workspaces.
- Both files are versioned and migrated like `settings.json`.
- A workspace whose folder or metadata is missing (moved or deleted) is still listed, by its last known name. If it was
  moved, the user can add it again from its new folder, which updates its index entry. A workspace whose metadata
  can't be read is listed as unreadable.
- If the index can't be read, no workspaces are listed and Tammi keeps a copy of it as `workspaces.invalid.json`.
- A repository's folder name must be a single folder name, never a path, so nothing Tammi does to a worktree can reach
  outside the Workspace Folder.

**Folder names.** A Workspace Worktree's folder defaults to the repository name (e.g. `api`). If two
repositories in the workspace have the same name, Tammi prefixes the owner (e.g. `acme-api`). The user
can change any folder name during setup.
- The owner comes from the URL of the remote that's fetched (`origin`, or the first remote if there's no `origin`),
  e.g. `acme` for `git@github.com:acme/api.git`. A repository with no remotes uses the name of the folder it's in.
- Names are compared ignoring case, as on Windows. A name the user chose counts as taken, and so does `.tammi`. If the
  owner doesn't tell two repositories apart, a number is added (e.g. `api-2`).
- Folder names follow the repositories chosen until the user edits them, like the workspace's folder name.

**Branches.** Git won't check out one branch in two worktrees, so each Workspace Worktree gets its
own branch. It is created automatically when the workspace is created:
- Tammi suggests a branch name from the task, e.g. `<task-key>-<slug>`. When there are no tasks or
  several tasks, it uses the workspace name instead.
  - The task key is its reference as in the suggested folder name, as written, so a JIRA key stays uppercase and
    JIRA links the branch to the issue. The slug is the title (or the workspace name) in lowercase words joined by
    hyphens, without punctuation. So `ABC-123` "Add some feature" suggests `ABC-123-add-some-feature`, and
    `acme/api#42` "Fix login" suggests `api-42-fix-login`. It's cut at a word to at most 80 characters.
  - It follows the tasks and the workspace name until the user edits it.
- The user can edit the suggested name before the workspace is created.
- The workspace has a default branch name. Each chosen repository has a branch input that starts as it, and follows
  it while the two are the same, so changing the default changes every repository still using it. The user can enter
  any other name for a repository, and is offered its existing branches as they type.
- A branch that already exists in the repository is reused, and one that doesn't is created. Tammi shows which under
  the input. A local branch is checked out as it is, and a branch that's only on the remote gets a local branch that
  tracks it. Git won't check a branch out if another worktree has it. For a reused branch the merge target is only what
  it's compared to for being merged.
  - Branches Tammi creates are removed again if creating the workspace fails. Existing branches are kept.
- **Base:** Tammi fetches each Local Repository, then branches from the remote's default branch
  (e.g. `origin/main`). The user can choose a different merge target for each repository, from its remote-tracking
  and local branches or by entering any commit-ish.
- The new branch doesn't track its base, so pushing it publishes it under its own name rather than to the base.

**Submodules.** When a Workspace Worktree is created, Tammi checks out its submodules automatically
(`git submodule update --init --recursive`).

**Renaming a workspace.** The Workspace View's **Manage Workspace** menu offers **Rename…**, which changes the
workspace's name (as checked when it's created) in its metadata and index entry, and on its tab. The Workspace Folder
keeps its name, so worktrees and running agents and terminals aren't affected. The workspace context file is written again
with the new name, without reading the tasks again. A workspace that can't be read can't be renamed.

**Editing tasks and repositories.** The Workspace View's **Manage Workspace** menu offers **Edit tasks and
repositories…**, a flow of two steps that reuse the Create Workspace steps for choosing tasks and repositories.
1. **Tasks.** The workspace's tasks are chosen already. The user adds or removes tasks as when creating a workspace.
   Tasks the workspace has don't choose repositories again; tasks added now do, as in the repository step.
2. **Repositories.** The workspace's repositories are listed as already in it: they can't be removed or chosen again,
   and their folder names are taken. A Remote-only Repository already cloned into the workspace counts as in it. The
   user chooses more repositories, each with a folder name and merge target. A Remote-only Repository offers both
   options, cloning it outside the workspace or into it, as when the workspace is created.
   They get the workspace's own branch unless they choose their own, as when it's created. The default can't be changed once the workspace has repositories. A workspace with
   none chooses the branch as when it's created.
- Tammi checks everything first, as when creating a workspace (plus that each new worktree's or clone's folder doesn't
  exist in the Workspace Folder, and that the branch doesn't exist in the added repositories), so nothing is cloned when
  a check fails. It then fetches each added repository and creates its worktree and submodules, or clones it into the
  Workspace Folder. The metadata (tasks and repositories) is written last. If a step fails or the user cancels, the
  added worktrees and their new branches, and the added clones, are removed, and the metadata stays as it was.
- The workspace's name and Workspace Folder don't change. The workspace context file is written again with the new tasks
  and repositories. Removing a repository from a workspace isn't part of editing: delete the workspace instead.

**Deleting a workspace.** The Workspace View and the details tab of a workspace that can't be read both offer it.
1. Tammi checks what would be lost and always asks the user to confirm. It lists the worktrees, and the clones in the
   workspace, with uncommitted changes or unpushed commits (including inside their submodules), and anything else in
   the Workspace Folder that isn't a Workspace Worktree, a clone the metadata lists, or `.tammi/` (e.g. files an agent
   wrote, or a full clone Tammi didn't make), since it's deleted with the folder. A worktree whose Local Repository is
   missing can't be checked, so it's listed too.
2. Tammi removes each Workspace Worktree (`git worktree remove`) and deletes each clone in the workspace, then the
   Workspace Folder, then the workspace's index entry. If a worktree has new changes, or something new appears in the folder, since the user confirmed, it stops
   and the user checks again. Links in the folder are deleted without what they point at. `.tammi/` is deleted last,
   so a folder that's only partly deleted is still the workspace and can be deleted again. A worktree whose folder
   is already gone is only unregistered, and one git no longer lists (e.g. after `git worktree prune`) is skipped. A
   clone whose folder is already gone is skipped.
3. Tammi offers to delete the workspace branches from the Local Repositories. A clone's branches went with it, so
   they're never offered. Branches that are merged or pushed are
   selected for deletion by default. Others are kept unless the user selects them. Other branches are never offered.
   - **Merged** means the branch's tip is reachable from its merge target (e.g. `origin/main`). Squash and rebase
     merges aren't detected.
   - **Pushed** means every commit on the branch is on a remote-tracking branch, as for unpushed commits on Home.
- **A workspace whose metadata can't be read** is deleted the same way. Worktrees are always created directly in the
  Workspace Folder, so Tammi finds them by looking at its folders. Their checked-out branches are offered, but not
  selected, because without the metadata Tammi can't tell they're the workspace's own. A clone in the workspace can't
  be told from any other full clone without the metadata, so it's listed as other content.
- **A workspace whose folder is missing, or now holds a different workspace,** only has its index entry removed. The
  folder isn't this workspace's to delete.

## Main Screens

### Home

- Lists existing workspaces with a status summary for each, so the user can see what needs
  attention without opening the workspace:
  - **Working directory changes** across the workspace's repositories (e.g. uncommitted changes)
  - **Agent status** for the workspace's AI agents (see [agent states](#agents))
  - **Pull Requests** from each repository's workspace branch, as the same badges as the Workspace View's
    [Repositories section](#workspace-view-tab)
- **Layout:** Home can split workspaces into tabs and into groups within a tab, each by **source** or **status**, or not
  at all (None). They are chosen with the View Options button (a cog) on Home, and can't both use the same split
  (unless both are None). The default is tabs by status, groups by source. Empty tabs and groups aren't shown. With no tabs, or no
  groups, their controls and headings are left out.
  - A workspace's **status** is its overall state, not a Task Status: **Requires Attention** (a Pull Request has failed
    checks, an agent needs input or failed, or the workspace can't be read), **Done** (every Pull Request is merged, so
    the workspace just needs deleting; its card offers a button for that), **In Review** (Pull Requests are open and
    their checks passed or there are none), **In Development** (uncommitted or unpushed changes, an agent at work, or
    Pull Requests that were closed) and **Planning** (no changes). The first that applies is used, in that order.
  - A workspace's **source** is where its first task comes from: a GitHub issue's repository, or a JIRA issue's project
    (with its integration). A workspace with no tasks is under "No task".
  - The order of statuses is configurable with the View Options button, by dragging them or with buttons.
  - Sources are ordered alphabetically (workspaces with no task last) unless the user chooses a **custom** order in View
    Options, which they set the same way. Sources they haven't placed follow the others, alphabetically.
  - View Options shows the status order beside the other options when the window is wide enough.
  - Clicking a workspace's card opens it. There is no Open button.
- **Header:** Home's header has, in order, the search box, the View Options button (a cog) and the New workspace
  button (a plus). The Repositories Tab's name filter sits in the same place in its header, after its Also show
  remote-only switch and before its buttons.
- **Search:** the search box narrows the workspaces, and the tabs and groups and their counts, to the ones that
  match as the user types. Each word must be found, ignoring case, in the workspace's name, a task key (e.g.
  `acme/api#42`), or a repository's folder name or branch; a workspace that can't be read matches by its name only. The
  box is focused when Home opens, and keeps its text when the user leaves Home and comes back.
- Each workspace shows a compact summary line (e.g. "2/3 repos changed · 1 agent needs input"). It can
  be expanded to show a breakdown for each repository and agent.
- A repository counts as **changed** when it has uncommitted changes (staged, unstaged or untracked)
  or unpushed commits, i.e. work that could be lost. Being **behind** the remote is shown separately,
  for information, and doesn't count as changed.
  - **Unpushed commits** are commits on HEAD that aren't on any remote-tracking branch. This doesn't depend on
    the upstream, so it works for new workspace branches (which track the merge target, or nothing) and for
    submodules (which usually have a detached HEAD). A repository with no remotes has no unpushed commits.
  - Changes and unpushed commits inside a submodule make its parent repository changed too.
- **Keeping git status current:**
  - Workspaces open in a tab watch their worktrees for file changes and update live.
  - Other workspaces refresh when Home is shown, and on a timer (interval in Settings). The Visualiser's window does
    the same while it's open: it reads them when it opens, and then on the timer.
  - While Home is reading the other workspaces, a progress bar shows under its header.
  - Agent status is always live, because Tammi runs the agent processes itself.
  - A workspace's card shows its open agents below the git badges, after a divider: an indicator for each, in the order
    they started (a spinner while Working, a bell icon when it Needs input, otherwise a dot coloured by its state),
    with the agent's name and state as its tooltip. Workspaces without open agents show nothing.
- Workspaces are listed in the order they were first saved or added, each with its name and Workspace Folder, and its
  Summary Note below them on one line, cut short when it doesn't fit (the whole note is its tooltip).
  A workspace whose folder or metadata is missing, or whose metadata can't be read, can't be opened. Its card says
  why in a few words ("Workspace folder missing" or "Corrupt"), and its Details button opens a tab with the full
  reason and the option to delete the workspace.
- Opening a workspace shows it in a **tab**. Several workspaces can be open at once. Opening a workspace that's
  already open shows its tab. A workspace's tab ends with the state of its agents, if it has any that are running or
  have failed: the one that most needs the user, in the order Error, Needs input, Working, then Idle or Running. It's
  shown like an agent's tab in the Workspace View (a spinner, an icon or a dot), and updates live. Agents that exited
  normally don't count.
- **Moving tabs:** the main tabs can be put in another order by dragging them, or with Ctrl+Shift+Left and Right on a
  focused tab. Only the tabs that can be closed move (workspaces, repositories, New workspace and AI Usage): Home and
  Repositories are always first and Settings is always last, and no tab can be moved before or after them. A new tab
  opens at the end.
- **Switching tabs:** Ctrl+Tab shows the next main tab and Ctrl+Shift+Tab the previous one, in the order they're in the
  bar, going round from the last to Home and back. Every main tab but Settings counts, including those there's no room
  for. From Settings, Ctrl+Tab shows Home and Ctrl+Shift+Tab the tab before Settings. It works
  wherever the focus is, terminals and editors included, so programs in a terminal don't get these keys.
- **New workspace button:** a + button follows the last of the tabs that can be closed (or Repositories when none
  are open), before Settings. It starts the Create Workspace flow, or goes back to its tab if the flow is already open.
  It stays in sight when tabs don't all fit.
- **Reopening tabs:** the workspaces open in tabs, their order and the tab that was shown are kept in the app's data
  folder as they change. When the app starts, it opens those tabs again, and shows the one that was shown, if any.
  A workspace that's no longer listed, or can't be read, is skipped. Each workspace's own tabs are restored when its
  tab is first shown (see Workspace View).
- **One instance:** only one copy of Tammi runs at a time, so the same agents are never started twice. Starting a
  second copy shows the running copy's window (restoring it if it's minimised) and exits. If the running copy can't be
  reached, it tells the user Tammi is already running instead.
- Starts the Create Workspace flow.

### Orphaned Workspaces (tab)

- **Getting there:** only from a warning on Home, shown while there are orphaned folders, whose **Review** button opens
  the tab. Home looks for them when it's shown, when the list of workspaces changes, and with each status refresh. The
  tab isn't reopened after a restart.
- **What's listed:** the folders directly in the default workspaces folder (Settings → General) that Tammi doesn't know.
  Left out are hidden folders, links, and folders that are or hold a listed workspace, the local repository of one of its
  worktrees, a Monitored Folder, a manually added local repository, a repository found in a Monitored Folder, a folder
  Tammi is creating or cloning into, or Tammi's data. Nothing is listed while the list of workspaces can't be read.
- **Deleting:** the user selects folders and chooses **Delete selected…**, which lists them for confirmation, with the
  git work that would be lost: worktrees with uncommitted changes or unpushed commits (or that can't be checked), and
  repositories cloned there. Only the folder itself and the folders directly in it are checked. Worktrees are removed
  from their local repositories, keeping their branches. Deleting a folder stops if it has become known to Tammi, or has
  new entries or changes since it was checked.

### Workspace View (tab)

- **Side panel** (in this order, top to bottom)
  - Tasks: the workspace's tasks
  - Agents
  - Repositories: the git status of each repository in the workspace
  - Tools
- **Tasks section:** a card for each of the workspace's tasks, in the workspace's order, with its source's logo, its
  short reference (as in suggested names, e.g. `api#42` or `ABC-123`, with the full key as its tooltip), its summary
  and its Task Status, as a chip coloured by its category. Clicking the card, once its task has been read, opens the
  task's page in the browser.
  - Tasks are read from their sources when the tab opens, and again on Refresh or when integrations are added or
    removed. Switching between open tabs doesn't read them again. Each task is read on its own, so a failing source
    doesn't hold up the others.
  - A task that can't be read says why: its Task Source isn't connected, it wasn't found (or the user can't see it),
    or the source failed (with the error as a tooltip).
  - **GitHub** issues have GitHub's issue statuses, in repositories that have them (they're in preview, so not all
    do yet): Backlog and Todo (to do), In progress and In review (in progress), and Done, Not planned and Duplicate
    (done). An issue without one (its repository doesn't have statuses, or it was closed before they arrived) is Open
    (to do), or Closed, Not planned or Duplicate (done), from the issue's state and why it was closed. **JIRA** issues
    have their own status and its category.
- **Side panel cards** that do something when clicked (a task's, an agent's and a repository's) do it wherever the card
  is clicked, and show it with a pointer and the card's colour on its border. Each card's name is also a button, so
  the keyboard can reach it.
- **Repositories section:** a card with the git status of each repository, in the workspace's order. Right-clicking a
  card opens a menu with a **Tools** submenu (see [Tools](#tools)). The whole card is coloured by what needs
  attention: danger when the worktree is broken or its status can't be read, warning when it has work that isn't
  pushed (uncommitted changes or unpushed commits) or is behind its upstream, in it or any of its submodules. A
  repository with no issues has no colour and no label, and looks like a card in the Tasks section. Each card has:
  - a label: Broken, Unreadable or Out of sync (behind, with nothing that could be lost). A clean repository, or one
    with uncommitted changes or unpushed commits (which its sections show), has none
  - its branch (or the commit, when HEAD is detached), with the branch's name as its tooltip
  - then, in sections under dividers as on Home: how far it's ahead of and behind its upstream, when it tracks one;
    its Pull Requests; and how many uncommitted changes it has
  - its submodules, nested under it, each with the same details, or "Not checked out"
  - a broken worktree says what's wrong (e.g. "Local Repository moved or deleted") instead
  - in its Pull Requests section, a badge for each [Pull Request](#github) from its workspace branch, oldest first, coloured by its
    state (grey for a draft, blue for open, green for merged, red for closed), with an icon for its state and its number.
    A draft or open Pull Request with checks ends with a dot for them: red if any failed, amber if any are running,
    green if all passed. The tooltip
    gives its repository, title and state. Clicking a badge opens the Pull Request in the browser (not the git graph).
    A repository with no Pull Requests shows no badge.
    - Pull Requests are found from the Local Repository's remotes (fetch and push URLs): each remote on a connected
      integration's service is a repository they can be on. When that repository is a fork, the one it was forked from
      is read too, so a fork's branch finds its Pull Request there without an `upstream` remote (nothing is shown, and
      no warning, if the token can't read it). Only Pull Requests whose branch is in one of the remotes' repositories
      count, so another fork's branch with the same name doesn't.
    - They're read when the tab opens, every 2 minutes while it's open, when integrations are added or removed, and on
      Refresh.
      While they're read again, the badges read before stay. When they can't be read, a warning icon says why (e.g. the
      token can't read pull requests), beside the badges read before.
- **Refresh:** the Repositories section's header has a Refresh button, which reads every repository's git status and
  Pull Requests again. It doesn't fetch. It spins until they've all been read.
- **Live updates:** while a workspace's tab is open (even when another tab is shown), Tammi watches each worktree's
  folder and its git data in the Local Repository: the worktree's git directory (index, HEAD and its submodules' git
  directories), the Local Repository's refs and the entries directly in its `.git` folder (e.g. `packed-refs`). So
  editing, staging, committing and fetching all update the status, whichever tool does them. Only the repository that
  changed is read again. Closing the tab stops watching, and so does starting to delete the workspace (it starts
  again if the delete is cancelled).
- **Git operations**, including the Git Graph
- **Git Graph:** a main area tab named `Git: <repository folder>` (e.g. `Git: api`), or `Git: <repository
  folder>/<submodule path>` for a submodule (e.g. `Git: api/libs/core`). It's opened from the **+** menu's **Git**
  item, which lists **Repository: `<name>`** for each repository and **Submodule: `<name>/<path>`** for each
  checked-out submodule (nested ones too), or by clicking a repository's card in the side panel (a checked-out
  submodule's part of the card opens the submodule's graph). Each repository or submodule has at most one graph tab
  at a time: opening it again, either way, shows the open one.
  - It lists commits newest first in topological order (children before parents), each with its lane and dot, its
    branch and tag labels, its subject, author, date and (if shown) short commit id. Merges join lanes, and lanes that
    end are reused, so the graph stays narrow. HEAD's dot is a ring, the branch HEAD is on is highlighted, a
    detached HEAD has its own label, and tags have a tag icon.
  - The columns (Graph, Description, Author, Date and Commit) have headings, which stay in view as the list scrolls.
    Right-clicking the headings opens a menu that shows or hides each column except Graph and Description. The Commit
    column (the short commit id) is hidden until it's shown. Below a divider, the menu shows or hides the rows' tags
    and remote-tracking branches (both shown until they're hidden). The details always show every label. Like the
    widths, these choices are shared by every graph until the app closes.
    Description takes the space left. Each other column can be resized from its edge towards Description: drag the
    handle, or focus it and use Left and Right. Double-clicking a handle resets its column. Until it's resized, the
    Graph column fits the graph's lanes, and a wider graph is cut off at the column's edge. The widths are shared by
    every graph until the app closes.
  - A toggle chooses which commits it shows: **Workspace branch** (HEAD, the workspace branch, its upstream and its
    merge target; HEAD and its branch's upstream for a submodule) or **Everything** (every local and remote-tracking
    branch and tag). It starts as Settings → Git says, which defaults to the workspace branch.
  - **Search:** a **Find** button at the end of the toolbar opens a search box below it, over the list, which finds
    commits by their id, the branches and tags on them, or their message. Enter searches. Pressing the button again,
    or Escape, closes it.
    - A full commit id, or the exact name of a branch or tag (matching case), goes directly to its commit.
    - Any other text finds the commits whose message (subject or body) contains it, or with a branch or tag whose name
      does, ignoring case. At least 4 hexadecimal digits also find the commits whose ids start with them. Stashes and
      working changes aren't searched.
    - The newest match (the first in the graph's order) is selected and scrolled to, reading as much more of the
      history as that takes. The box says which match of how many it is, and its **Previous** and **Next** buttons (or
      Shift+Enter and Enter) select the newer and older ones, wrapping around. Closing the box clears the search,
      keeping the selection, as does changing which commits are shown.
    - The commits shown are searched first. If none match, or they don't include the commit an exact query names,
      every branch and tag is searched, and finding it there switches the graph to **Everything**. That switch isn't
      saved as the setting.
  - **Branches:** right-clicking a commit opens a menu that can create a branch on it (named in a prompt, and
    checked out or not). For each local branch on the commit, the menu can check it out, merge it into the
    checked out branch ("Merge"), rebase the checked out branch onto it ("Rebase", both only for a branch that isn't
    checked out, also offered for remote-tracking branches, and not on a detached HEAD; conflicts are left in the working directory), rename it (its remote
    branch isn't renamed) and delete it; the checked out branch can't be deleted, and the workspace branch can't
    be renamed or deleted. "Delete branch" is a submenu offering the local branch, the remote branch it tracks or both
    (the remote choices need an upstream). A remote-tracking branch on the commit can be checked out, which creates a
    local branch that tracks it, or deleted from its remote. Every delete, including a tag's, asks for confirmation
    first, naming what will be deleted. A failure (e.g. local changes in the way, or a
    branch checked out in another worktree) is shown above the graph, and the graph is read again either way.
  - Large histories stay fast: only the rows in view are drawn, and commits are read 500 at a time as the list
    scrolls. The repository stays open while the tab is, so later pages don't walk the history again.
  - Selecting a commit (by clicking it, or with Up, Down and Home) shows its details beside the list, top to bottom:
    - a bar with its short id in the middle. Clicking the id copies the full id.
    - its subject, in larger text, written as in the message.
    - its message's body, which scrolls. The split below it resizes it, by dragging or by focusing it and using Up and
      Down, down to three lines. Double-click resets it. Its height is kept like the details' width. A message with
      no body has neither.
    - its authors: the author, the committer when they're someone else, and anyone in the message's
      `Co-authored-by:` trailers. The section collapses to its heading, with the author's name beside it.
    - after a divider, the files it changed compared with its first parent, with renames detected, and how many were
      modified, added, deleted and renamed, each as a coloured icon (a pencil, a plus, a trash can and an arrow) and a
      number, leaving out any with none. A toggle shows them as a list (each file's name in bold, then its folder) or
      as a tree of folders, each with a folder icon and, after its name, the same counts for the files in it, which
      start open and can be closed and opened, with folders holding only one folder joined (e.g. `src/app`). Each file keeps
      its A, M, D or R.
    - Every graph shows files the same way, and the list or tree choice is kept in the settings, so it's the same
      after a restart. Like the columns, whether Authors is collapsed is shared by every graph until the app closes.
    - Selecting a changed file shows its diff (see below), and selecting it again takes the diff away.
  - **Working changes:** the top row of the graph is the changes not yet committed, joined to HEAD by a dashed line,
    with how many files are unstaged and staged. It is only shown while there are changes, and after the last one is
    committed the selection moves to HEAD's commit. Selecting it turns the details into the commit panel: the files with
    unstaged changes, the staged files below them (a toggle in the panel's heading shows both as a list or as a tree of
    folders, which start open and show how many of their files were modified, added, deleted and renamed, as in a
    commit's tree, and have a Stage or Unstage button, shown on hover, that moves all their files; the same list or tree
    choice, kept in the settings, as the changed files of a commit; select files, with Ctrl-click to add to the selection; the last one selected has its diff shown, which goes when it's
    deselected; the
    Stage, Stage all, Unstage and Unstage all buttons move them between the two, as does double-clicking a file), the
    commit message's subject and body (a bar above them resizes the body, down to one row: drag it, or focus it and
    use Up and Down, and double-click resets it, and the height is kept like the details' width; the unstaged and staged files share the rest of the height evenly),
    and the Commit button, which needs a staged file and a subject. A counter at the end of the subject counts down the
    characters left of a soft limit, 72 unless the Git settings say otherwise: it's green until 10 are left, orange from
    there to the limit, and red once the subject is over it, which can still be committed. The message is
    kept in git's own `COMMIT_EDITMSG` file in the repository's git directory (a submodule's own, for a submodule) as
    it's typed, and read from there when the panel opens; a commit clears it. Staging, unstaging and committing use the
    git CLI, so hooks run, and a failure is shown under the message. A submodule whose checked-out commit differs from
    the one the repository records is listed like a file, marked S, and staging it records the commit it has checked out;
    its diff shows the old and new commit. The submodule's own uncommitted files aren't part of it: commit them from the
    submodule's own graph tab first.
  - **Diffs:** a file's diff (a commit's changes to it, or a working change's unstaged or staged changes) is shown in
    place of the list of commits (the details stay beside it) in a read-only diff editor (see
    [Technical constraints](#technical-constraints)), with old and new line numbers and the changes within a line
    highlighted, unified (the default) or side by side. Deselecting the file, or the close button in its top right, goes
    back to the list, which keeps its scroll position and selection. Binary files say so instead, as does a file with a
    version over 5 MB, which is too large to show.
    - The editor compares the whole of the old and new text itself, so changes may be grouped differently from
      `git diff`. The working file is read as git would store it, and a change of line endings alone isn't marked.
    - **Syntax highlighting:** the language is chosen from the file's name, or else its first line. Every language the
      Monaco Editor can highlight is included; others (e.g. TOML) are plain text. Code isn't checked, so nothing is
      underlined as a mistake.
    - **Settings:** how diffs are shown is chosen in the diff's own header: the layout (unified or side by side) is
      always visible, and a settings button beside the close button opens a popover with ignoring whitespace, tab width
      and context lines. There's no diff section in Settings. Each choice is saved with the other settings, so it applies
      straight away, including to diffs already open in other graphs, and is used for the next diff opened, like the file
      list or tree view.
    - **Whitespace:** whitespace changes are shown by default. They can be ignored at the start and end of lines. It only
      changes what is shown, never the files. Any future staging by hunk or line must use the real, unfiltered diff. A
      conflicted file's comparison of both sides always shows whitespace changes, as the resolved file is made from it.
    - **Context lines:** unchanged lines shown around each change, 5 by default. The others are folded away, and can be
      shown from the diff.
    - **Tab width:** how many columns a tab is drawn as, 1 to 16, 6 by default.
    - **Side by side:** the old version on the left and the new on the right. When the space for the diff is narrower
      than 700 pixels (the details panel can be wide) it shows as unified instead.
    - A submodule's diff (the old and new commit) is shown as those two lines, whatever the settings.
    - Not yet: showing whitespace, wrapping long lines and hiding line numbers.
  - The split between the list and the details is resizable: drag it, or focus it and use Left and Right. Double-click
    resets it. The details' width is kept as a fixed width in pixels (see [Layout state](#technical-constraints)), so
    every graph opens with it, even after a restart. Each side keeps a minimum width: when the window is too narrow
    for the kept width, the details are narrower for the time being, and go back to it when there's room.
  - While it's shown and the workspace's tab is open, it reads the repository's refs again whenever the repository
    changes, and reads the graph again only if they've changed (e.g. after a commit, fetch or checkout), keeping the
    selection. A graph that isn't shown does the same when it's next shown. Refresh reads it again on demand.
  - Like terminals, graph tabs stay when the workspace's tab closes. Closing a graph's tab closes the repository, and
    deleting the workspace closes its graphs.
- **Agents**: start, interact with and stop AI agents (see [Agents](#agents))
- **Agents section:** a card for each of the workspace's open agents, in the order they started, with its icon, its
  [state](#agents) as an icon (a progress spinner while Working, a dot while Idle or Running) and the card's colour: blue for Working, the warning
  colour (as a repository with changes) for Needs input, grey for Idle, Running and Exited, red for Error. Needs input
  and Error also tint the card's background. Clicking the card shows its tab. Cards have no Stop button: closing the
  agent's tab stops it. An agent that ended with an error shows its exit code.
  - The header shows, right after the title, a chip for each state the agents are in, in the state's colour and holding
    the number of agents in it. On its right are two buttons: **History**, which opens the History tab, and
    **New Agent**, a menu of the Agent Definitions, each with where to start it (as the New menu's).
  - The **History tab** (one per workspace, closed with its × like any tab) lists the workspace's Agent Sessions as
    cards. First come the sessions of its running agents, in the order they started, highlighted with an edge in the
    colour of their [state](#agents) (blue, or the warning colour when it Needs input, with a tinted background) and
    their state as a tinted badge at the top right; then its recorded sessions that aren't running, most recently
    started first. A card has its agent's icon and the last title the agent set (see Terminals) at the top left, or
    else its agent's name; under it, a line each for when the session was started, when it was last resumed (if it
    has been) and, once it has ended, when it ended. A session recorded before Tammi kept when it was started says
    when it was last started instead. At the bottom, a
    badge on the left with the repository it was started in (none if it was the Workspace Folder) and, on the right,
    the buttons: Show, which shows a running agent's tab, or for a past session, Resume, which opens it in a new tab,
    and Forget. A session whose agent can't resume it says why instead. Past sessions aren't in the side panel.
    Like terminals, it stays when the workspace's tab closes; it isn't restored after a restart.
  - An Agent Session is recorded as ended when its agent's process ends (including when Tammi closes), or when the
    agent moves to another session (e.g. after Claude Code's `/clear`). Resuming it clears the end. When it was first
    started is kept, so resuming it doesn't change that.
  - An Agent Session's last title is recorded with it, a few seconds after the agent changes it (so a title that keeps
    changing, e.g. animated while the agent works, isn't written each time) and as soon as the agent ends. Clearing
    the title keeps the last one. A resumed session keeps its title until the agent sets another, and a new session
    (e.g. after Claude Code's `/clear`) starts with the terminal's current title.
- **Workspace notes:** the dashboard shows the Detail Note between the workspace's name and its sections, scrolling
  when it's long. The **Edit notes** button beside the name replaces the dashboard with an editor for both notes, with
  the Detail Note in the Monaco Editor, until **Save** or **Cancel** (Ctrl+S in the Monaco Editor saves too). Saving a
  blank note removes it. Unsaved text is kept while the workspace's tab is open, so leaving the dashboard doesn't lose
  it, but it isn't kept when Tammi closes.
  - The Detail Note is shown as markdown, with tables, task lists, strikethrough and bare web addresses as links. It
    may hold text pasted from anywhere, so it can't put markup or script in the app: raw HTML is shown as text, only
    web and mail links are links, and they open in the browser. Images are shown as links, so showing a note loads
    nothing from the network.
  - Agents aren't given the notes: they aren't in the workspace context file.
- **Main area tabs:** the main area has its own row of tabs, below a small divider. The first is always the
  **dashboard** (an icon, no name), which the view shows until the user opens something else. The dashboard shows, in this order,
  the workspace's tasks, its repositories' git status, its agents with their states, and its Pull Requests (open ones
  first) with their state, checks and review decision (approved, changes requested or review required; GitHub has no
  separate "rejected"). It uses the side panel's cards, so each is clicked the same way. Then come the
  workspace's terminals, agents and Git Graphs, in the order they started or opened, until the user moves them: they
  can be dragged, or moved with Ctrl+Shift+Left and Right, but always stay between the dashboard and the **+** tab. A
  new one opens at the end. The same goes for a repository's tab, whose own Git Graph is always first. A terminal's tab starts with a terminal icon. An agent's tab starts with the agent's icon, and ends (before its close button) with its state: a blue spinner while Working, a coloured bell icon when it Needs input, and otherwise a dot coloured by its state. The
  last is always a **+** tab, which opens a menu of things to start: **Terminal**, **Git** (see Git Graph), then each
  Agent Definition (in the order agents are offered). Terminal and each Agent Definition have a submenu of
  **Workspace** and **Repository: `<name>`** for each repository.
- **Terminals**: any number of embedded terminals, shown as tabs alongside agent sessions. A new
  terminal opens in the workspace folder by default, or the user can open one in a specific repository.
  The shell defaults to PowerShell on Windows (`pwsh` if installed) and `$SHELL` on Linux, and can be
  changed in Settings.
  - A terminal is named "Terminal" when it's in the Workspace Folder, or after the repository's folder (e.g. `api`).
    A name already used by one of the workspace's open terminals gets the first free number (e.g. "Terminal 2").
  - A program can rename its own tab by setting its terminal's title (the `OSC 0` and `OSC 2` escape sequences, e.g.
    `printf '\e]0;My title\a'`). The tab, and an agent's card on the dashboard, in the agents list and on Home, then
    show that title instead of the name, until the program clears it (an empty title). The name stays unique and is
    used for nothing else. Titles are plain text with control characters removed.
  - The user can rename a terminal's or agent's tab: **Rename…** in its right-click menu edits the name in the tab
    (Enter or clicking away keeps it, Escape doesn't). The user's name is shown wherever a program's title would be,
    and the program's titles no longer change it. **Use automatic name** in the same menu, or an empty name, removes
    it, so the program's title (or else the name) shows again. Names needn't be unique, and are at most 100 characters.
    An agent's is recorded with its Agent Session, so it has it again when the session is resumed, and the History tab
    shows it instead of the last title. Terminals aren't restored after a restart, so their names aren't kept.
  - Closing a terminal's tab ends its shell, and shows the next tab (or the previous one, or else the dashboard).
    A terminal whose shell has exited stays, marked as exited, until its tab
    is closed.
  - Terminals keep running when the workspace's tab closes (see [Lifetime](#agents)). Each one keeps its latest
    1 MiB of output, so reopening the tab shows it again, and the view shows the tab it was showing.
  - Deleting a workspace closes its terminals and agents first.
- **Agents** open as tabs alongside terminals, and work like them, except:
  - An agent is named after its Agent Definition when it's in the Workspace Folder (e.g. "Claude Code"), and after
    its definition and repository folder when it's in a repository (e.g. "Claude Code (api)"). A name already used by
    one of the workspace's open agents gets the first free number (e.g. "Claude Code 2"). A resumed session is named
    after the folder it was started in.
  - Closing a running agent's tab stops it (ends its process). Its session can still be resumed.
  - A session that's already running in one of the workspace's agents can't be resumed again.
  - **Copy and paste:** Ctrl+Shift+C and Ctrl+Shift+V on every platform. On Windows, as in Windows Terminal,
    Ctrl+C also copies when text is selected (otherwise it interrupts the process) and Ctrl+V pastes.

### Visualiser (window)

A separate window, not a tab, that shows the state of everything at once. Each workspace is a ball, and each of its
open agents orbits it, throwing off particles that show what it's doing. It's opened with the **Visualiser** button at
the right of the footer, which brings the window forward instead if it's already open. There is only ever one.

- **Workspaces:** every workspace is drawn, whether or not its tab is open. Its colour is the colour of its status tab
  on Home, and its status is worked out the same way (see [Home](#home)): **Requires Attention** is red, **In Review**
  amber, **In Development** blue, **Done** green and **Planning** white. How it's drawn is a setting: a ball of
  animated **Plasma** (the default, each ball running slightly faster or slower than the others so they drift out of
  step) or a soft **Glow**.
- **Layout:** workspaces are grouped by source as Home groups them (see [Home](#home)). Sources are always in
  alphabetical order with "No task" last, whatever order Home is set to. A source's workspaces fill an offset grid:
  rows of about equal length, each shifted half a space from the one above, so every workspace is the same distance
  from its neighbours. The groups are boxes as big as their grids, and are set out in rows in the same way: a wide
  group takes the room of as many cells as it needs, every other row is shifted half a cell, and the number of rows is
  the one whose shape best fits the window. When the window is too small for everything, the workspaces, the agents'
  orbits and their dots all shrink together (down to a fifth of their size) until it fits.
- **Agents:** each of a workspace's agents orbits it as a dot in the colour of its state (see [agent states](#agents)):
  blue while **Working**, amber when it **Needs input**, red on **Error**, and grey for anything else (**Running**,
  **Idle** or **Exited**). A closed agent disappears.
  - A working agent orbits faster, and its particles stream out behind it along the path it came by.
  - An agent that needs input pulses slowly like a beacon, and one that failed throws off quick sparks. Running and idle
    agents give off a faint drift, and an exited one hardly any.
  - When an agent stops working, it throws out a one-off burst of particles in the colour of the state it moved to.
    A setting turns this off.
  - Agents end when a workspace's tab is closed (see [Lifetime](#agents)), so they leave the visualiser until it's opened again.
- **Interaction:**
  - Hovering a workspace shows a tooltip with its name, status, source and how many agents it has (and how many are
    working). Hovering an agent shows its name, its state and its workspace. The tooltip is a dark translucent panel
    that glows in the colour of what's hovered, and a ring marks the hovered ball or dot.
  - Clicking a workspace, or one of its agents, opens the workspace in the main window (or shows its tab if it's
    already open) and brings the main window to the front.
- **Keeping it current:** it follows agents as they change state, and git status and Pull Requests as they're read.
  Statuses are read when the window opens and then every status refresh interval from Settings, as on Home, until it's
  closed. Workspaces open in a tab are live, so they aren't read. While a workspace's status is being read again (for
  example just after its tab opens), it keeps the status it last had, rather than briefly changing colour.
- **Window:**
  - It's titled "Tammi Visualiser" and stays above other windows by default (a setting).
  - It opens at the smallest size it can be (400×300) until the user has resized it. Its size, position and whether it's
    maximised are kept (see [Technical Constraints](#technical-constraints)). If it was left where no screen shows its
    top left corner any more (for example a monitor was disconnected), it opens centred over the main window instead,
    and if it would then go past the edge of the screen it goes back to its default size.
  - Closing it only closes the visualiser: the main window, workspaces and agents are unaffected.
  - Trails are drawn by fading each frame rather than clearing it. Where the fade stops depends on the web view's
    engine, so the page measures it when it starts and fades to exactly the background colour, to leave no grey
    patches where something was drawn.
- **Settings:** the visualisation type, the burst and keeping the window on top are in Settings → Visualiser.

### Settings

Settings are grouped into sections, listed in a vertical tab list down the left of the screen:

- **General**
  - Default Workspace Parent Folder (defaults to `Workspaces` in the user's home folder)
  - Suggested workspace name: the template, with its placeholders listed, a warning for text in braces that isn't
    one, and examples of the names it suggests (see [Name and locate the workspace](#core-flow-creating-a-workspace))
  - Suggested folder name: separator, case and whether to start with the task's reference, with examples of the
    folder names it suggests
  - Theme: Auto (the default), Light or Dark. It applies straight away. Auto follows the system theme and changes with
    it, e.g. when the system switches to dark mode in the evening. On Linux the theme is read from the desktop's
    appearance setting (the XDG desktop portal), because the web view doesn't always follow it; where it can't be read,
    the web view's own detection is used.
  - Log level: Trace, Debug, Information (the default), Warning or Error. It applies straight away. A button opens the
    folder the log files are in (see [Technical Constraints](#technical-constraints)) in the system file manager.
  - Updates: whether Tammi checks for a newer release when it starts (on by default), whether pre-releases count
    (off by default), and a button to check now. See [Installing and updating](#installing-and-updating).
- **Integrations:** the connected integrations, each with its connection status, in alphabetical order
  - A single Add button opens a menu of the integration types (Bitbucket, GitHub, JIRA), in alphabetical order.
  - The user adds Bitbucket Cloud, GitHub (github.com or a GitHub Enterprise Server) and JIRA sites, authenticates them again with a new
    token, tests them and removes them.
  - Tammi checks a token with the service before saving it, so a rejected token is never saved and an integration is
    never added without working credentials.
  - Each integration's status is checked when the section opens and on demand: connected (with the account's name),
    not authenticated (no token saved), authentication failed (the token was rejected), or couldn't connect (with the
    reason, e.g. the service can't be reached or there's no credential store).
  - Removing an integration deletes its token. An integration's ID comes from the service it connects to (`github`
    for github.com, `github-<host>` for an Enterprise Server, `bitbucket` for Bitbucket Cloud, `jira-<host>[-<path>]` for a JIRA site), so connecting
    the same service again gives the same ID, and workspace tasks from it find their source again. The same service
    can't be connected twice.
- **Git**
  - The versions of the git CLI and of libgit2 (used through LibGit2Sharp) that Tammi uses
  - **Author:** the name and email address git records on commits (`user.name` and `user.email` in the user's global
    git config, `git config --global`). Tammi uses the git CLI and the user's own config, so these apply to every git
    tool on the computer, and the section says so. Clearing one unsets it.
  - **SSH keys:** the key pairs in the user's SSH folder (`~/.ssh`): each `.pub` file with a private key next to it,
    with its type, comment and SHA256 fingerprint. Like the author, they're shared with every SSH tool.
    - **Generate:** Ed25519 (the default) or RSA 4096 with `ssh-keygen`, given a file name (suggested from the type,
      e.g. `id_ed25519`, and never one that's taken), a comment (the author's email by default) and an optional
      passphrase, entered twice. Tammi finds `ssh-keygen` on the path, or on Windows in Git for Windows. Without it,
      keys can't be generated. The SSH folder is created for the user only if it's missing.
    - **Remove:** deletes both files, after the user confirms. It can't be undone, and Tammi doesn't remove the key
      from services.
    - **Copy public key** to the clipboard.
    - **Add to a service:** for each integration that supports SSH keys (GitHub and Bitbucket), the key shows whether
      it's on the account (added, not added, or unknown when the token can't list keys), with an Add button. Tammi adds
      it through the service's API, titled with the computer's and key's names. If the token isn't allowed to, Tammi
      copies the public key and opens the service's page for adding a key, and says why. JIRA has no SSH keys.
    - **Not loaded by SSH:** SSH only tries a key on its own when it has a default file name (`id_ed25519`, `id_rsa`,
      …). A key with any other name that no `IdentityFile` in `~/.ssh/config` names would never be offered to the
      remote (git fails with `Permission denied (publickey)`), so the key shows a warning, including keys that were
      renamed or already there. The default fix is a **Host entry** (`Host <host>`, `IdentityFile`,
      `IdentitiesOnly yes`) for each configured integration's SSH host (GitHub Enterprise Server hosts too), shown as
      ticked hosts the user can untick before confirming. Hosts the key isn't added to start unticked, and hosts
      with an entry naming the key are left out. The entries go before the first `Host *` entry, because SSH uses the
      first value it finds for each option. The config is created if missing and its other content is kept. The Generate
      form's file name field warns about a non-default name too, and points to this Host entry option.
  - What a [Git Graph](#workspace-view-tab) shows when it opens: the workspace branch (the default) or everything
  - **Auto-fetch:** a switch, on by default (see [Git](#git))
- **Repositories**
  - Monitored Folder(s), each with how many repositories were found in it
  - Manually added local repositories
  - Status refresh interval for workspaces that aren't open (whole minutes from 1 to 1440, default 5)
- **Agents**
  - **Supported Agents** are always listed, and can't be edited or removed. Each one shows whether its CLI is ready:
    Tammi finds the command and runs it to get its version (e.g. `claude --version`). If that fails, it says why
    (not found, failed with an error, or didn't finish) and links to the agent's install guide. The user can check
    again after installing it.
  - **Custom Agents** are added, edited, reordered and removed by the user. Each one has a name, command, arguments,
    initial prompt arguments, session ID arguments and resume arguments, and shows the command lines it starts with. Each agent needs its own name, ignoring
    case and surrounding spaces, including the Supported Agents' names. A name that's already used is still saved,
    but shown as an error until it's changed.
  - Agents are offered in that order: the Supported Agents, then the Custom Agents.
  - The agent to start when a workspace is created: **None** (the default) or one of the agents. It's recorded by
    name. If no agent has that name now (e.g. it was renamed or removed), None is shown and no agent starts, but the
    name is kept until the user chooses again, so an agent that gets the name back is started again.
  - The initial prompt style: **Prefill** (the default) or **Submit**. Prefill types the prompt into the agent's input
    about two seconds after it starts, without sending it, so the user can edit it and send it themselves. Submit passes
    it to the agent with its initial prompt arguments, so the agent acts on it straight away.
  - The initial prompt template. A menu fills it in with one of three predefined prompts, ticking the one in use. Each
    tells the agent to read the workspace context file, and to read it again for the tasks' latest details, since Tammi
    rewrites it when they change. Then it has the agent:
    - **Implement the tasks:** start making the changes.
    - **Plan the change:** plan the changes, and wait for the user to approve the plan before making them.
    - **Read the tasks only** (the default): stop, and wait for the user's instructions.

    Clearing the template restores the default.
- **Tools**
  - What tools open for a workspace with only one repository: the repository (the default) or the Workspace Folder
    (see [Tools](#tools)).
  - The tools (see [Tools](#tools)). First Terminal, with the terminal shell's settings (below). Then the other
    predefined tools (the file manager first, then the others alphabetically), each with whether its executable was found (and where), what it opens, its scope (folder tools)
    and its command. Then the custom tools, added as a folder or file tool (which can't be changed afterwards), then
    edited and removed like Custom Agents (but not reordered: they're listed alphabetically when the page opens, and stay put as they're edited). Each shows its kind, whether its executable was found, the
    placeholders it can use, warnings for placeholders it can't use or that don't exist, and the command it starts. A
    **Look again** button finds the executables and icons again, e.g. after installing a tool.
  - A custom tool's settings are hidden until its card is expanded (with the arrow in its heading), except for a tool
    that's just been added, so the list stays short.
  - Each tool but Terminal has a switch beside its name that enables it. A disabled tool's card is collapsed to its
    icon, switch and name.
  - Terminal shell: executable and arguments. Leaving the executable empty uses the platform shell, with its own
    arguments. Changes apply to terminals started afterwards.

Lists of arguments (for the terminal shell and Custom Agents) are edited one argument per line, so they need no
quoting. Blank lines are ignored.
- **Visualiser**
  - **Workspace visualisation:** how the visualiser draws each workspace: **Plasma** (the default), a ball of animated
    plasma, or **Glow**, a soft glow. Either is in the colour of the workspace's status. It applies straight away,
    including in a visualiser that's already open.
  - **Burst when an agent finishes working:** a switch, on by default. When an agent stops working, it throws out a
    one-off burst of particles in the colour of the state it moved to. It also applies straight away.
  - **Keep the window on top:** a switch, on by default. It keeps the visualiser's window above other windows. It
    also applies straight away.
- **About:** the Tammi version, and the git CLI and libgit2 versions

Changes are saved as soon as they're made. The settings live in `settings.json` in the app's Config folder (see
[Technical Constraints](#technical-constraints)):
- The file has a `version`. When its layout changes, the version goes up and Tammi migrates older files as it
  loads them. A file from a newer Tammi is read as far as possible.
- Missing settings take their default values, and out-of-range values are brought into range.
- If the file can't be read, Tammi uses the defaults, says so on the Settings screen, and keeps a copy of the file
  as `settings.invalid.json` so the next save doesn't lose it.

## Git

Operations available in the Workspace View:
- Status and the git graph
- Fetch, pull and push
- Stage, unstage and commit
- Discard and reset
- View diffs

**SHA-256 repositories** (`git init --object-format=sha256`) aren't supported yet: libgit2 can't read them, though the
git CLI can. Tammi recognises them and says so instead. A repository cloned outside a workspace is kept on disk but not
added to the Repository Catalogue. A clone into a workspace fails, and is removed like any failed step.

**Discard and reset** both lose work, so they ask for confirmation first.
- **Discard** is in the right-click menu of the working changes' unstaged files (for the selected files, or the file
  clicked) and folders (for the files in the folder). It restores tracked files from the index and deletes untracked
  files (not ignored ones). Staged changes are kept. The *Discard all* button in the list's heading does this for every
  unstaged change.
- **Stash** is in the same menu, on staged and unstaged files and folders, and stashes those files.
- **Reset** is in a commit's context menu, as *Soft reset…*, *Mixed reset…* and *Hard reset…*. It moves the current
  branch to that commit. Soft keeps the changes since then staged, mixed (git's default) keeps them as unstaged
  changes, and hard discards them. It isn't offered when HEAD is detached.

**Fetch, pull and push** are buttons in each git graph tab, so they apply to the repository or submodule the tab is
for. They run the `git` CLI, so the user's git config and credential helpers apply, and Tammi never prompts for
credentials (a git that would need a terminal prompt fails instead).
- **Fetch** gets every remote, pruning deleted branches, and also fetches the repository's checked-out submodules.
- **Auto-fetch:** a git graph does the same fetch when its tab is switched to, and every 5 minutes while it's shown. An
  auto-fetch never starts within 1 minute of that graph's last fetch (automatic or not). The limit doesn't apply to the
  Fetch button. The Fetch button spins while it runs, and
  Pull and Push stay enabled: one clicked then waits for it to finish. A failure isn't shown. After the remote refuses
  authentication, the graph stops auto-fetching, so a credential prompt doesn't keep coming back, until a fetch, pull
  or push in it works. It can be turned off in
  Settings → Git, which applies straight away, including to graphs already open. The times aren't settings.
- **Pull** brings the checked-out branch up to date with its upstream. It follows the user's `pull.rebase` and
  `pull.ff` config, and merges when neither is set. A conflicted pull is left in the working directory, where the
  conflicts show in the working changes to resolve.
- **Push** pushes the checked-out branch. A branch with no upstream is pushed to `origin` (or the only remote) and
  starts tracking it.
- When a push is rejected as non-fast-forward (e.g. after a rebase or amend), the error offers **Force push**, if a
  dry run shows it would be accepted. Otherwise it says to pull. Only
  clicking it force pushes, with `--force-with-lease` and `--force-if-includes` so it still refuses if the remote
  branch has commits that were never in the local one, even if auto-fetch has fetched them. A rejection
  that says to fetch first just says to pull.
- Pull and push need a branch, so they fail with a clear message on a detached HEAD (as submodules usually are).
- While one runs, git's progress is shown under the toolbar and the buttons are disabled. A failure is shown there
  too, worded for what went wrong (authentication, unreachable remote, conflicts, uncommitted changes that would be
  overwritten, a rejected push, no remote or upstream), with git's own output under it.
- When it finishes the graph is read again, and the side panel's status follows from the repository's watched files.

**Local hooks** are the scripts git runs at points in its work (see `git help hooks`), e.g. `post-checkout` after a
checkout, a clone and when a worktree is added, so it can set up a new Workspace Worktree (copying a file that isn't
committed, installing dependencies). They live in the repository's hooks folder, which isn't committed and is shared by
all the repository's worktrees, so a hook added to a Local Repository runs in every workspace's worktree of it.
- A Local Repository's tab (from the Repositories Tab) has a **Hooks** section at the end of its side panel, collapsed when the tab opens. It lists the hooks
  git would run, in alphabetical order, each with when git runs it, or a warning that git skips it because it isn't
  executable. `.sample` files and other files that aren't hooks are left out. Its + button offers the hooks it doesn't
  have yet, each with when git runs it.
- Git finds the hooks folder (`git rev-parse --git-path hooks`), so `core.hooksPath` is followed when it's set, and the
  section and editor say so, as that folder may be shared with other repositories or committed.
- Clicking a hook opens it in a **hook editor**, a secondary tab of the repository's tab named `Hook: <name>`, with the
  script in the Monaco Editor, highlighted as a shell script, in the app's light or dark theme. A hook that's new starts as a shell script with a note on when git runs it, and a
  new `post-checkout` hook with a place to set up a new worktree (git passes it a previous HEAD of zeros). It isn't
  written until the user creates it. Changes that aren't saved stay while the tab is open, and are dropped when it
  closes.
- **Save** (**Create** for a new hook) writes the script with line feeds, which Git for Windows' shell needs too, and
  makes it executable. Ctrl+S in the editor does the same. **Revert** reads it again. **Delete** asks for confirmation, deletes the file and closes the tab.
  A hook that isn't executable offers **Make executable**. On Windows git runs every hook, so this doesn't arise.
- Tammi runs git through its CLI, so hooks run when it creates a workspace: a `post-checkout` hook that fails makes
  `git worktree add` fail, and creating the workspace with it.
- Only hooks git runs can be created, so nothing outside the hooks folder can be written.

**Submodules are supported** by all of these. Submodules appear in status, and the operations can be
applied inside them. Creating and switching branches, stashing, merging, rebasing and history rewrites
are left to other tools for now.

## Tools

- A **tool** opens the Workspace Folder, a repository or a file in another app. There are two kinds:
  - **Folder tools** open a folder, e.g. VS Code or the file manager. Each has one entry for each folder its scope
    includes (the Workspace Folder, and each repository).
  - **File tools** open files found in the repositories by their **file patterns**, e.g. Visual Studio for `*.sln`,
    `*.slnf` and `*.slnx`. Each has an entry for each file found, and none where there aren't any. For the Workspace
    Folder, every repository is searched. Patterns are looked for in a repository and its subfolders, ten folders
    deep, skipping hidden folders (e.g. `.git`), `bin`, `obj`, `node_modules`, `packages` and links. A file name
    pattern (e.g. `*.sln`) matches files in each of them. A path pattern (e.g. `.devcontainer/devcontainer.json`) is a
    path from each of them, and can name hidden folders. A leading `/` keeps a pattern to the repository's own folder
    (e.g. `/global.json`). `*` and `?` are wildcards, and case is ignored. A file that several patterns match is found
    once, matched by the first of them.
- Each tool has: **kind**, **name**, **menu item name** (file tools only), **file patterns** (file tools only),
  **executable**, **arguments**, **scope** (folder tools only), **icon** and **enabled/disabled**. The executable is a
  name on the search path or a full path, with environment variables (`%NAME%`) filled in. Arguments are passed
  as-is, without a shell, so a path with spaces needs no quoting.
- A file tool's **menu item name** says what its menu calls each file it found: the **file name** (the default), the
  **file name without extension**, the **launch folder** (the name of the folder the tool starts in, e.g. the folder
  holding `.devcontainer/`) or the **full path**. The menu adds the file's repository, unless it's the full path. The
  predefined Dev Container tool uses the launch folder, and Visual Studio the file name.
- The arguments can have **placeholders**, filled in for each entry (matched ignoring case). The name has none: a
  placeholder in a name written by an older version is left out of it.
  The placeholders are:
  `{PreferredFolder}` (the folder the tool should open: see below), `{LaunchFolder}` (the Workspace Folder or
  repository the entry is offered for), `{WorkspaceFolder}`,
  `{RepositoryFolder}` (the repository the entry is offered for, or that the file is in), and, for file tools only,
  `{FileDirectory}`, `{FileName}`, `{FileNameWithoutExtension}`, `{FilePath}`, `{MatchFolderName}` (the name of the `{MatchFolder}`) and `{MatchFolder}` (the folder the
  pattern matched from: the file's folder for a file name pattern, or where a path pattern starts, e.g. the folder
  holding `.devcontainer/`). A file tool starts in its `{MatchFolder}`. An entry is left out where a placeholder it
  uses has no value (e.g. `{RepositoryFolder}` for the Workspace Folder). Other text in braces is left as it is, and
  Settings warns about it.
- **Workspaces with one repository:** a setting says what launching a folder tool (Terminal included) from the Tools
  section opens in a workspace with only one repository: **the repository** (the default) or **the Workspace Folder**.
  The tool's menu still lists both. `{PreferredFolder}` is the same as `{LaunchFolder}`: the entry's own folder. The
  predefined folder tools open it, and new custom folder tools start with it as their argument.
- **Scope** sets what a folder tool is offered for: the Workspace Folder, the repositories, or both (the default).
  File tools have no scope: they open the files they find, wherever they find them, so they're offered for both.
- The side panel's **Tools section** lists each tool once, whatever its kind, in this order: the Terminal, then the file manager; Tammi's other tools (predefined and
  custom) alphabetically by the name shown; then the repositories' own tools, alphabetically. Each
  tool has **places** it can be launched, which its menu lists (right-click it, or use its ⋮ button), even where
  several start the same command: for a folder tool, **Workspace** and then **Repository: `<name>`** for each
  repository; for a file tool, each file it found, with its repository. Clicking a tool launches it directly when it
  has one place; for a folder tool in a workspace with one repository, it launches the one the single-repository
  setting prefers. Otherwise, a click opens the menu to pick from. Right-clicking a repository's card opens a menu
  with a **Tools** submenu of every tool that can open that repository. Menus close on Escape or a click outside
  them, and stay inside the window.
- Launching a tool from the Tools section (by clicking it, or from its menu) pulses its background once, briefly, to
  show the click was seen while the tool starts.
- A tool is only offered when it's enabled and its executable is found (except Terminal, which has none).
- **Icon:** the application's own icon by default, or one of Tammi's generic icons (application, code editor, IDE,
  container, folder, terminal), or a custom image file, chosen with the system's file dialog (PNG, SVG, JPEG, GIF,
  WebP, ICO or BMP, up to 1 MB). When the application's or custom icon can't be found, the tool's generic icon is
  shown. Application icons are found:
  - on Linux, from the application's desktop entry (`.desktop` file) in the XDG data folders: the one whose `TryExec`
    or `Exec` command is the executable, or has its name (ignoring `.sh`). Its `Icon` is a path, or a name looked for in
    the `hicolor` icon theme and `pixmaps`.
  - on Windows, as the icon the shell shows for the executable. A batch file (e.g. VS Code's `bin\code.cmd`) uses the
    icon of the executable with its name in the folder above (`Code.exe`), if there is one.
- **Predefined tools** come with Tammi, built as ordinary tool definitions. They can be enabled or disabled, but not
  changed or removed. The Tools section lists them, and the **custom tools**, as above:
  - **Terminal** is special: it opens one of Tammi's own terminals in a new tab of the Workspace View (in the
    `{PreferredFolder}`), rather than starting an app, so it's the same as **+** → Terminal, which stays. It has
    no executable and is always enabled: Settings has no switch for it. It's always first, in Settings and in the
    tools lists.
  - **VS Code:** `code {PreferredFolder}`.
  - **Dev Container:** a file tool, named `Dev Container - {MatchFolderName}` (e.g. `Dev Container - Alpha`), for `.devcontainer/devcontainer.json` and `.devcontainer.json`, running
    `devcontainer open {MatchFolder} --config {FilePath}`. It opens the folder the configuration belongs to (the one
    holding `.devcontainer.json`, or the parent of the `.devcontainer` folder) in the container the file describes, so
    each project of a monorepo with its own configuration has its own entry. It needs the `devcontainer` CLI that VS Code's Dev Containers extension installs (its
    "Install devcontainer CLI" command).
  - **Visual Studio** (Windows only): a file tool for `*.sln`, `*.slnf` and `*.slnx`, named
    `Visual Studio - {FileName}`, started through the Visual Studio Version Selector
    (`%CommonProgramFiles(x86)%\Microsoft Shared\MSEnv\VSLauncher.exe {FilePath}`), which picks the version of Visual
    Studio each solution was made for.
  - **Rider:** `rider {PreferredFolder}`, found on the search path (e.g. JetBrains Toolbox's scripts folder).
  - **File manager:** `explorer {PreferredFolder}` (File Explorer) on Windows, `xdg-open {PreferredFolder}` on Linux.
- Every other tool is an external app, and **keeps running when Tammi exits**. On Linux they're started in their own session (with
  `setsid`), without Tammi's terminal or output. On Windows, a batch file (e.g. a launcher script on the search path)
  runs without a console window. A file tool starts in the file's folder, and a folder tool in its folder.
- **Repository tools** are commands a repository defines for itself, in `.tammi/tools.jsonc` in its own folder, e.g.
  to build, test or run it. They're offered in the Workspace View when the repository is in the workspace, after the
  other tools, and in the repository card's **Tools** submenu, and in the Tools section of a repository's tab opened
  from the Repositories Tab. They're only offered for their own repository, and can't be enabled, disabled or changed
  in Settings: the file is the repository's.
  - The file is JSON, with comments and trailing commas allowed, and its setting names are matched ignoring case:

    ```jsonc
    {
      "tools": [
        {
          "name": "Run the API",              // required
          "command": "dotnet run",            // required: as typed into a shell
          "workingDirectory": "src/Api",      // optional: relative to the repository's folder (the default)
          "type": "terminal",                 // optional: "terminal" (the default) or "shell"
          "os": ["linux", "windows"],         // optional: "linux", "macos", "windows", one or a list (default: all)
          "architecture": "x64"               // optional: e.g. "x64" or "arm64", one or a list (default: all)
        }
      ]
    }
    ```
  - **Type:** `terminal` opens a terminal tab (in the Workspace View, or the repository's tab), named after the tool, in its working directory,
    and types the command into the terminal shell once the shell has started (when it first writes, e.g. its prompt,
    or after five seconds), followed by Enter. The shell stays open when the command ends. `shell` runs the command in
    the background, without a window or output, with `/bin/sh -c` on Linux or PowerShell's `-Command` on Windows
    (`pwsh`, or Windows PowerShell without it). Like other external tools, it keeps running when Tammi exits.
  - A tool is only offered on the operating systems and architectures it lists. Two tools can share a name if they're
    for different ones (e.g. a `Build` for Linux and another for Windows).
  - In a workspace with several repositories, the Tools section adds the repository's folder name to each repository
    tool's name, e.g. `Build (api)`. Its tooltip shows the command, and its icon is the generic terminal icon
    (`terminal`) or application icon (`shell`).
  - A working directory must stay inside the repository. A tool with a mistake (no name or command, an unknown type,
    operating system or architecture, a working directory outside the repository, or the same name as an earlier tool
    for the same platform) is left out, and the Tools section shows what's wrong under the tools, for each repository
    with problems. A setting Tammi doesn't know is reported but the tool is still offered. A file that isn't valid JSON
    offers no tools, and says so. A missing file is not a problem.
  - **Adding a tool:** the Tools section's **+** button (in the Workspace View and a repository's tab) opens a menu of
    **Repository Tool** and **Global Tool**. Global Tool goes to Settings → Tools, where custom tools are added.
    Repository Tool opens the **New Repository Tool** tab (one per workspace or repository's tab, closed with its ×
    like any tab), unless the workspace has no repositories. Its form has the repository (when the workspace has
    several), the name, the command, the working directory (typed, or chosen with the system's folder dialog from the
    **Choose…** button in the field), the kind of program, and the operating systems and architectures (`x64`, `x86`,
    `arm64` and `arm`) it's for. It keeps what's written while other tabs are shown.
    - The working directory is checked as it's typed or chosen, and the field says under it if it's absolute or
      outside the repository. The tool can't be added until it's fixed.
    - **Kind of program** sets the type: a **command-line program** (e.g. a build, the tests or a dev server) runs in
      a terminal tab (`terminal`), and ends when the tab is closed or Tammi exits; a **desktop app** (e.g. an editor)
      runs detached from Tammi (`shell`), so it stays open when Tammi exits.
    - The operating systems and architectures are tick boxes, all ticked at first, as a tool is offered on every one
      unless it says otherwise. At least one stays ticked: unticking the last ticks them all again. With all ticked,
      the file names none, so the tool is offered on every one, including those the form doesn't list.
    - **Add Tool** adds the tool to the repository's file, creating the file (and `.tammi/`) if it doesn't exist, then
      closes the tab, and the Tools section lists it. The tool goes after the last one in the list, indented like it,
      with only the settings that aren't defaults, and the rest of the file (comments, layout, line endings and a byte
      order mark) is kept. A file with no `tools` list gets one.
    - It isn't added, and the form says why, if the file isn't valid JSON or isn't an object with a `tools` list, or
      if the tool would have a problem (e.g. the name of another tool for the same platform), as the file is checked
      as it would be read.
    - The form says the file is the repository's, and that committing it shares the tool.
  - **Editing and deleting a tool:** a repository tool's menu (right-click it, or its ⋮ button) has, after its places, a
    divider, then **Edit Tool** and **Delete Tool…**.
    - Edit Tool opens a tab named `Edit <tool name>` (one for each tool, like the New Repository Tool tab otherwise),
      with the same form filled in from the file, without the repository, which can't be changed. **Save Tool** writes
      the tool where it was in the list, indented like it, keeping the rest of the file, then closes the tab. Comments
      inside the tool's own object aren't kept.
    - Delete Tool… asks first, in the Tools section, as the file is shared once it's committed. Deleting removes the
      tool with the comma after it, and its line if it's on one of its own, with a comment after it on that line. The
      last tool in the list takes the comma before it instead.
    - Either is checked as the file would be read, as adding is. The tool is found in the file as it was when the tools
      were read: if it's been changed in the file since, nothing is changed, and the form or the Tools section says so.
  - The file is read when the tools are worked out, and again when it may have changed, so editing it or checking out
    a branch that changes it updates the tools. In a workspace, that's whenever something in the repository changes
    (as seen by its git status). A repository's tab watches the repository's own folder (not its subfolders) and its
    `.tammi` folder.
- The entries are worked out when the workspace's tab opens, and again when the workspace or the settings change.

## Agents

- Agents run as **CLI processes inside the embedded terminal component**. The user interacts with them
  through the terminal, just as they would outside Tammi.
- Agents are **pluggable**. Each Agent Definition has a name, a command and arguments. Supported Agents have
  built-in definitions; Custom Agents are configured much like a custom tool.
- **Working directory:** an agent starts in the Workspace Folder by default, so it can see and change
  every repository. The user can start it in a single Workspace Worktree instead.
- **Task context:** Tammi writes the workspace's task details (title, description, links) to a markdown
  context file in `.tammi/` and keeps it up to date. When an agent starts, Tammi sends it an
  **initial prompt** telling it about the context file. The initial prompt is configurable, with a
  placeholder for the context file's path. Each Agent Definition says how the prompt is passed to its CLI.
  - The context file is `.tammi/context.md`. Its **Tasks** section has a subsection for each task, in the workspace's
    order: its key and title, a link to its page, its Task Status (with its category), its repository's page if it belongs to one, and
    its description as the source gives it (markdown from GitHub, wiki markup from JIRA). A workspace without tasks
    gets a file that says so.
  - A separate **Repositories** section follows, because the Workspace Folder isn't a git repository itself and an
    agent started in it can otherwise be confused. It says so, then has a subsection for each Workspace Worktree: its
    folder, its branch and its merge target. A workspace without repositories gets a line that says so.
  - It's written each time the workspace's tasks have all been read (see [Tasks section](#workspace-view-tab)): when
    the tab opens, on Refresh, when integrations are added or removed, and when the task list changes. It's only
    rewritten when its contents change, and always in full, so an agent never reads half a file. A task that can't be
    read is listed by its key, with why, and its earlier details aren't kept. If the file can't be written, the Tasks
    section says why.
  - Starting an agent that takes an initial prompt writes the file first if it doesn't exist yet (e.g. while the tasks
    are still being read), listing the tasks by their keys until their details are read. If it can't be written, the
    agent doesn't start, and says why. An agent that doesn't take an initial prompt starts without it.
  - Running agents aren't told when the file changes.
  - How the prompt is given depends on the **initial prompt style** setting. With **prefill** (the default), the agent
    starts without it, and Tammi types it into the agent's terminal as a bracketed paste about two seconds later,
    without pressing Enter. With **submit**, it's passed as the initial prompt arguments say. Either way, only agents
    with initial prompt arguments are given one.
  - The template's placeholder is `{contextFile}`, replaced with the file's full path. The rest of the template is
    sent as it is. Resumed Agent Sessions aren't sent the prompt again.
  - An Agent Definition has two lists of arguments. Its **arguments** are passed every time it starts. Its
    **initial prompt arguments** are added after them only when there's a prompt to send, with `{prompt}` where the
    prompt goes: `{prompt}` alone passes it as a positional argument, and `--prompt` then `{prompt}` as an option's
    value, so the option is left out with the prompt. A definition without initial prompt arguments doesn't take an
    initial prompt, and starts without one. Claude Code takes it as its positional argument.
  - The prompt is always passed as one argument, exactly as written. On Windows, a CLI that's a batch file (e.g.
    `claude.cmd`, installed with npm) runs through `cmd.exe`, so Tammi also escapes `cmd.exe`'s special characters.
    `cmd.exe` can't pass on line breaks, so a template with several lines can't be sent to a batch file: starting
    the agent fails and says why. The predefined templates are each a single line.
- **Claude Code** is the first Supported Agent. Others (e.g. Codex CLI, Gemini CLI) can be added as Custom Agents,
  and may become Supported Agents later.
- **Status** comes from the process (running, exited and exit code). Where an agent offers hooks or
  status events (e.g. Claude Code hooks), Tammi uses them for richer states. In keeping with the
  principles, hooks are supplied when Tammi launches the agent (e.g. through CLI arguments), never by
  changing repository files.
- **States**, shown on Home and in the Workspace View:

  | State | Meaning | Needs hooks |
  |-------|---------|-------------|
  | Working | The agent is busy | Yes |
  | Needs input | The agent is waiting on the user (e.g. a question or permission prompt) | Yes |
  | Idle | The agent has finished its turn | Yes |
  | Running | The process is running, but finer detail isn't available | No |
  | Exited | The process ended normally, or the user stopped it | No |
  | Error | The process crashed, was killed by something other than Tammi, or exited with a non-zero code | No |

  Agents with hooks use Working / Needs input / Idle while running. Agents without hooks show Running.
- **Hooks:** each Agent Definition says whether its agent has hooks, and how they're supplied and read. Only Supported
  Agents have them for now. Custom Agents have none, and show Running.
  - Tammi runs a small HTTP server on the loopback address (`127.0.0.1`, on a port chosen when it's first needed).
    Hooks POST each event to it as JSON. Each agent gets its own random token, passed in its environment as
    `TAMMI_AGENT_HOOK_TOKEN` rather than its arguments, so other users can't read it from the process list. The hooks
    send it as a bearer token, and events with an unknown token are refused. The token stops working when the agent
    ends.
  - Tammi answers each event with an empty response, so hooks never change what the agent does. If Tammi can't be
    reached, the agent carries on without it. If the server can't start, agents start without hooks and show Running.
  - An agent with hooks shows Running until its first event.
  - **Claude Code** gets HTTP hooks in its `--settings` argument, which it merges with the hooks in its own settings
    files. Nothing is written to disk. Its events map to states like this:

    | Event | State |
    |-------|-------|
    | `UserPromptSubmit`, `PostToolUse`, `PostToolUseFailure`, `PermissionDenied`, `ElicitationResult` | Working |
    | `PermissionRequest`, `Elicitation`, `PreToolUse` for `AskUserQuestion` and `ExitPlanMode`, `Notification` for a permission prompt or MCP elicitation | Needs input |
    | `Stop`, `StopFailure`, `Notification` for `idle_prompt` | Idle |

    Claude Code doesn't report some moments, so the state can lag: before the first prompt (e.g. on its folder trust
    dialog) it shows Running, after the user answers a permission prompt it shows Needs input until the tool finishes,
    and after the user interrupts a turn it shows Working until Claude Code reports it idle a minute later. Hooks
    don't run where Claude Code's settings turn them off (e.g. `disableAllHooks`, managed `allowManagedHooksOnly`, or
    an `allowedHttpHookUrls` list without Tammi's URL), and the agent then shows Running.
  Stopping an agent hangs up its terminal and kills the process if it doesn't exit, so the exit code it then
  gets doesn't mean it failed: a stopped agent is Exited, whatever its exit code.
- **Lifetime:**
  - Closing a workspace tab ends its agents' processes to save resources, so none is left running with no tab to show
    it. If any are running, Tammi asks first, saying how many, and the user can keep the tab. The agents stay in the
    workspace's saved tabs, so opening the tab again resumes their Agent Sessions (as after a restart), at the cost of
    launching them again. Home stops showing their status while the tab is closed. Terminals and git graphs aren't
    closed: they keep running in the background, and reopening the tab reattaches to them.
  - Closing Tammi warns if any agents are running, saying how many, and the user can cancel. Then it ends all
    terminal and agent processes. Running terminals alone don't warn.
  - **Agent Sessions can be resumed across app restarts.** Tammi records each Agent Session (its ID, the
    agent's name, the folder it was started in and when it was last started) in `.tammi/agent-sessions.json`.
    Later, the user can return to it using the agent's own resume command (e.g. `claude --resume <session-id>`).
    - Tammi gets the session ID in either or both of two ways:
      - **Setting it at launch:** Tammi makes up a UUID and passes it with the Agent Definition's **session ID
        arguments**, with `{sessionId}` where the ID goes (Claude Code: `--session-id {sessionId}`).
      - **From the agent's hooks**, when they report it. Claude Code's hook events all carry the session's ID, so
        Tammi follows the agent when it moves to another session in the same process (e.g. after `/clear`) and
        records the new session too. Only Supported Agents have hooks, so Custom Agents need session ID arguments.
    - The definition's **resume arguments** resume a session (Claude Code: `--resume {sessionId}`). They're added
      after its arguments in place of the session ID arguments and the initial prompt, which the session already
      has. The agent resumes in the folder the session was started in.
    - An agent's sessions are recorded only when its definition has resume arguments and a way to get the ID. Custom
      Agents have neither list unless the user sets them.
    - A session is resumed with the Agent Definition that has its agent's name now. If none has, or that definition
      can no longer resume sessions, the session is still listed but can't be resumed.
    - Only session IDs that Tammi could have made (UUIDs) are resumed, so a changed file can't pass the agent other
      arguments.
    - The file is versioned like `settings.json`. If it can't be read, no sessions are listed, and Tammi keeps a copy
      of it as `agent-sessions.invalid.json` before it next changes the file.
    - The user can forget a session, so it's no longer offered.
  - **Interrupted sessions are flagged.** Tammi records with each Agent Session whether its agent is part way through
    its work (Working or Needs input), updating it as the state changes, so it's known even if Tammi is killed. A
    session that ended that way (e.g. Tammi or the workspace's tab closed) is **interrupted**. When it's resumed, the
    Workspace View shows a warning under its tab bar, whichever tab is shown, naming the agent and saying there may be
    unfinished work in the workspace. There's one for each interrupted agent. It goes when the agent starts Working
    again or the user dismisses it, and until then the session stays interrupted, including after another restart.
    Agents without hooks don't report their work, so they're never flagged.
  - Plain terminals aren't restored after a restart.
  - **Agent and Git Graph tabs are reopened after a restart.** Tammi keeps the agents and Git Graphs open in each
    workspace in `.tammi/open-tabs.json`, updating it as they open and close (not as Tammi closes and ends every agent).
    The first time a workspace is opened after Tammi starts, its agents are resumed from their recorded Agent
    Sessions and its Git Graphs are opened, in their old order (as the user last arranged them). The tab that was shown is shown again (the dashboard if it was the dashboard or a terminal). An agent whose session can't be resumed, or a graph
    whose repository is no longer in the workspace, isn't reopened, and the view says so. Agents without a recorded
    session aren't kept. Terminals are left out, as keeping them would depend on the terminal supporting it.
  - **A repository's tab reopens its Git Graphs after a restart.** A Local Repository's tab (opened from the Repositories
    page) keeps the Git Graphs of its submodules and other worktrees, and which of them was shown. They reopen in their
    old order the next time Tammi starts, and the one that was shown is shown again. One whose folder is gone isn't
    reopened. Terminals, agents and hook editors in a repository's tab aren't kept: terminals as for workspaces, agents
    as they have no stored session there, and hook editors as they're quick to open again.
  - **The order of the main tabs is kept.** Workspace and repository tabs reopen in the order they were in, mixed
    together as they were. Every tab control keeps its tabs the same way, in `open-workspace-tabs.json` (app data) and
    each workspace's `.tammi/open-tabs.json`: `tabs`, in tab order, and `active`, the one that was shown, each tab being
    `{ kind, id, path, tabs, active }` with the parts that don't apply left out.

## Integrations

### Bitbucket

- Provides **repositories** and **Pull Requests**, but no tasks: Bitbucket has retired its issue tracker. It works with
  Bitbucket Cloud (bitbucket.org), which can be connected once. Bitbucket Data Center isn't supported yet: its API
  differs (projects, HTTP access tokens), so it needs its own implementation.
- **Authentication:** the Atlassian account's email address (a setting) and an API token with scopes (kept in the
  credential store), sent as basic authentication. The token needs the scopes
  `read:pullrequest:bitbucket`, `read:repository:bitbucket`, `read:user:bitbucket` and `read:workspace:bitbucket`. App
  passwords aren't supported, because Atlassian is retiring them. When Bitbucket says a scope is missing, Tammi says which scopes it needs.
- **SSH keys:** to add SSH keys from Settings → Git, the token also needs the scopes `read:ssh-key:bitbucket` and
  `write:ssh-key:bitbucket`, which are optional so existing tokens keep working. Tammi lists the account's keys
  and adds one at `users/{uuid}/ssh-keys` (Bitbucket has no path for the current user; the UUID comes from `user`), labelled with the computer's and key's
  names. Without the scopes, the key's status is unknown, and adding it opens Bitbucket's SSH keys settings page with
  the public key on the clipboard. A key Bitbucket refuses is counted as added if it's already on the user's account.
  SSH host: `bitbucket.org`.
- **Repositories** are those the user is a member of (`role=member`: owned, administered or contributed to) in each
  workspace they can access (`user/workspaces`, then `repositories/<workspace>`), because Bitbucket has no single list
  of them. Each has its HTTPS and SSH clone URLs; the user name Bitbucket puts
  in the HTTPS URL is left out so it matches other forms of the same URL.
- **Pull Requests** are read from each Bitbucket repository a workspace repository's remotes point at, for the
  workspace branch's name as the source branch, in every state, oldest first. Only those whose source is in one of those
  repositories count. Their checks are the PR's commit statuses (builds): failed if any failed or stopped, in progress
  if any hasn't finished, otherwise passed. Their review is changes requested if any participant asked for changes,
  approved if every reviewer approved, and review required if a reviewer hasn't yet. When the token can't read
  statuses, the Pull Request is shown without checks; when it can't read Pull Requests, the repository says so.
- **Rate limits:** when Bitbucket asks Tammi to wait a few seconds, it waits and retries. Bitbucket usually limits by
  the hour, so otherwise the request fails and says when to try again. Lists are read page by page, following the
  links Bitbucket gives, but only on its own API host.

### GitHub

- Provides **tasks** (issues), **repositories** and **Pull Requests**. It works with github.com and with GitHub Enterprise Server,
  given its API URL.
- **Authentication:** a personal access token (fine-grained, or classic with the `repo` scope for private
  repositories), kept in the credential store. Fine-grained tokens need read access to commit statuses, contents, issues,
  metadata and pull requests on the repositories to include: GitHub's issue search leaves out private repositories'
  issues unless the token can read their contents, and Pull Requests and their checks need commit statuses and pull
  requests. A fine-grained token belongs to one account or organisation, so an organisation's private
  repositories need a token owned by that organisation (or a classic token).
  - For github.com, Settings links to GitHub's new fine-grained token page with the token's name, description and
    read-only Commit statuses, Contents, Issues, Metadata and Pull requests permissions, and write access to the account's Git SSH keys, filled in.
    GitHub can't fill in the owner or repository access,
    so the user chooses them. An Enterprise Server's link opens its token settings, because servers before 3.20 can't
    fill in the details, so the help lists the permissions instead. The help for github.com doesn't repeat what the link fills in.
  - GitHub has no way to list a fine-grained token's permissions, so when a fine-grained token is saved or tested,
    Tammi reads the latest commit of one private repository the token reaches. If that's refused, the integration is
    still connected but shows a warning that private issues won't appear in searches until the token can read
    Contents. Repositories the token wasn't given at all can't be detected, and classic tokens aren't checked.
  - **SSH keys:** to add SSH keys from Settings → Git, a fine-grained token also needs read and write access to the
    account's Git SSH keys (classic tokens: `write:public_key`), which the token link fills in. Without it, the key's status is unknown, and adding it opens GitHub's page for adding a key with
    the public key on the clipboard. A key GitHub says is already in use counts as added if it's on the user's account.
- **Task keys** are GitHub's issue references, `owner/repo#number`. Pull requests aren't tasks.
- **Finding tasks:**
  - **Assigned:** the user's open issues that aren't in progress (`is:open -category:started assignee:@me
    archived:false`): In progress and In review issues are left out. Issues in repositories without issue statuses
    have no category, so every open one counts as still to do.
  - **Text search** covers the open issues (`state:open`) in the user's own repositories, the organisations that own
    repositories they can reach (`org:`), and other users' repositories they collaborate on (`repo:`, so those users'
    other repositories aren't searched). Tammi reads these from the user's repositories and remembers them for 10 minutes. A search that covers
    many accounts and repositories is split into several requests. GitHub's search qualifiers (e.g. `label:bug`) can
    still be added to the text.
  - A task key or an issue's URL finds that issue, in any repository the token can read.
- **Pull Requests** are read with one GraphQL request for each GitHub repository a workspace repository's remotes
  point at (`/graphql` on github.com, `/api/graphql` on an Enterprise Server), asking for those whose head branch has
  the workspace branch's name, up to 20, oldest first. Their checks are GitHub's combined status of the latest
  commit's check runs and commit statuses. When the token can't read checks, the Pull Request is shown without them.
  When it can't read pull requests, the repository says so. A repository that doesn't exist or that the token can't see
  has none, but when none of a workspace repository's GitHub remotes can be found, it says the token can't reach them
  (a fine-grained token only reaches the repositories chosen for it).
- **Repositories** are those the user owns, collaborates on or reaches through an organisation. Each has its HTTPS and
  SSH clone URLs.
- **Rate limits:** when GitHub asks Tammi to wait a few seconds, it waits and retries. For longer waits, the request
  fails and says when to try again.

### JIRA

- Provides **tasks** (issues). It works with JIRA Cloud and with JIRA Server and Data Center, given the site's URL.
  Each JIRA site is a separate integration.
- **Authentication:**
  - **JIRA Cloud:** the Atlassian account's email address (a setting) and an API token (kept in the credential store).
    The token can be one without scopes, or one with the JIRA scopes `read:jira-user` and `read:jira-work`. Tokens
    with scopes only work through Atlassian's API gateway (`api.atlassian.com/ex/jira/<cloud ID>`), so when the site
    rejects a token, Tammi reads the site's cloud ID (`_edge/tenant_info`) and tries the gateway, then keeps using
    whichever worked. Only reading the user (`myself`) is rejected at the site: searches and issues answer as if
    the request were anonymous, so a private project shows nothing. So before anything else, Tammi reads the user to
    find which route a token works on, and does so again for a new token. When the gateway says a scope is missing,
    Tammi names the scopes it needs.
  - **Server and Data Center:** a personal access token (JIRA 8.14 or later), kept in the credential store. When
    JIRA wants a CAPTCHA solved after failed logins, Tammi asks the user to log in to JIRA in a browser.
- **Task keys** are JIRA's issue keys, e.g. `ABC-123`. A moved issue is read with its new key.
- **Finding tasks:**
  - **Assigned:** the user's issues that are still to do
    (`assignee = currentUser() AND statusCategory = "To Do" ORDER BY updated DESC`).
  - **Text search** covers the site's issues that the user can see and that aren't done
    (`text ~ "<words>" AND statusCategory != "Done" ORDER BY updated DESC`), since a JIRA site is the
    organisation's own. Characters that JQL treats specially are left out of the words.
  - An issue key, or a URL on the site that shows an issue (its page, or a board or search with `selectedIssue`),
    finds that issue.
- **Descriptions** are in JIRA wiki markup, as REST API version 2 returns them on every deployment. They aren't
  converted to markdown.
- **Rate limits** are handled as for GitHub.

## Installing and updating

- **Install:** the release has two bootstrap scripts, `install.sh` (Linux) and `install.ps1` (Windows). Each downloads the
  latest framework-dependent archive for the OS and architecture into the versioned folder in the user's app data
  directory, then runs Tammi. Tammi creates or updates its application menu link on startup. The .NET 10 runtime must
  already be installed.
- **Update:** when Tammi starts, and the setting is on, it looks for a release newer than the running version. If there
  is one, a bar under the app bar asks whether to update. If the user agrees, the core app downloads and installs the
  release and points the menu link at it. The new version is used the next time Tammi starts. Pre-releases only count if
  the setting is on.

- **Old versions:** when Tammi starts, it deletes installed versions, keeping the running one, any newer ones and the
  two before the running one.
- A copy that isn't running from a version folder (e.g. a build from source) doesn't check for updates or delete anything.

## Technical Constraints

- **Framework:** .NET MAUI Blazor Hybrid. The UI is written once as Blazor components in a shared
  Razor class library, and each platform has its own host:
  - **Windows:** a .NET MAUI app hosting the UI in a `BlazorWebView`
  - **Linux:** a Photino.Blazor app hosting the same UI, because .NET MAUI doesn't officially support Linux desktop
- **Platforms:** Windows and Linux at minimum, with other platforms possible later
- Platform-specific services (PTY, file system watching, launching processes, the folder picker and app
  data paths) are reached through interfaces in shared code, with an implementation for each host.
- **App data** lives in `%LOCALAPPDATA%\Tammi\{Config,Data,Cache,Logs}` on Windows, and in the XDG base
  directories on Linux (`~/.config/tammi`, `~/.local/share/tammi`, `~/.cache/tammi` and `~/.local/state/tammi/logs`
  by default).
- **Logging:** Tammi logs to the console and to a log file for each day in the Logs folder, through Serilog. It keeps
  the last 7 days' files, and starts a new file when one reaches 10 MB. The framework's own messages are only logged
  from Warning up, unless the log level is Trace.
- **Window state:** Tammi opens its window at the size it had when it was last closed, maximised if it was then.
  The state is kept in `window-state.json` in the Data folder, apart from the settings. If it's missing or can't be
  read, the window opens at its default size.
- **Visualiser window state:** the [Visualiser's](#visualiser-window) window keeps its own size, position and whether it's
  maximised in `visualiser-window-state.json` in the Data folder, apart from the main window's state, so the two
  windows never share a size. Sizes and positions are in pixels. They're saved as the window changes, after
  changes have stopped, and when it closes. A maximised window keeps the size and position it had before. If the file is
  missing or can't be read, the window opens at its default size, centred over the main window.
- **Layout state:** the sizes the user gives parts of the window (so far, the width of a Git Graph's commit details and
  the height of its message body) are kept in `layout-state.json` in the Data folder, apart from the window state,
  which the host writes as the window closes. It's written each time the user finishes resizing. If it's missing or
  can't be read, the parts have their default sizes.
- **Credentials** for integrations live in the platform secret store, never in settings or data files:
  - **Windows:** Windows Credential Manager, as generic credentials named `Tammi:<key>`, saved for the local
    machine only.
  - **Linux:** the Secret Service (e.g. GNOME Keyring or KWallet), through libsecret. libsecret is a system
    library and isn't shipped with Tammi. When libsecret is missing or no Secret Service is running, Tammi
    shows an error saying how to install one, and integrations can't be authenticated.
  - Each integration has one secret. Values that aren't secret (e.g. a JIRA site URL or user name) are settings.
- Web-based UI components (e.g. xterm.js for the terminal) can be used inside the Blazor UI.
- **Git access is hybrid:**
  - **LibGit2Sharp** for fast in-process reads: status, the git graph and history.
  - **The `git` CLI** for writes (fetch, pull, push, stage, commit) and for worktree and submodule
    operations. This keeps full compatibility with the user's git config, credential helpers and hooks.
  - A `git` install is therefore required.
- The embedded terminal (used for both the Terminal and Agents) needs a PTY behind the platform service
  interfaces, with xterm.js as the renderer:
  - **Windows:** ConPTY (Windows 10 1809 or later). The process runs in a Job Object, so closing the terminal can
    end every process it started (e.g. a long-running command), not just the shell. Closing the pseudoconsole hangs
    them up, and the job is ended if they haven't exited a few seconds later.
  - **Linux:** a `/dev/ptmx` pseudoterminal. The process is started with `posix_spawn` rather than `forkpty`,
    because a .NET process can't safely run code in a forked child before `exec`. `posix_spawn` starts the new
    session and opens the terminal without any code in the child. This needs glibc 2.29 or later.
  - Links in the terminal's output (plain `http(s)` URLs, and OSC 8 hyperlinks) open in the user's browser when clicked.
    Other schemes are ignored, as the output comes from a process and a link could otherwise start a program.
  - Keys reach programs with all their modifiers when a program asks for a keyboard protocol: win32-input-mode,
    which ConPTY asks for on Windows, and the kitty keyboard protocol on Linux (e.g. Claude Code, fish). For programs
    that use legacy input (e.g. bash, zsh), Ctrl+Enter, Ctrl+Delete and Ctrl+Backspace, which it can't encode, are
    translated to a line feed, Alt+D and Alt+Backspace. Ctrl+Delete is translated with a protocol too, and Ctrl+Enter
    with the kitty protocol, because Claude Code doesn't bind them as pressed. Copy and paste keys and the right-click
    stay with Tammi either way.
  - xterm.js is vendored in the UI library (`wwwroot/lib/xterm`), so the app needs no network access or npm build.
    It's a 6.1 beta, as the keyboard protocols aren't in a stable release yet.
- The code editor (for git hooks and Detail Notes) and the diff editor (for file diffs) are the Monaco Editor, vendored the same way
  (`wwwroot/lib/monaco`). It's Monaco's AMD build, which needs no bundler, with every language's highlighting and
  without the web workers of its language services.

## Open Questions

None at the moment. Add new questions here. When one is resolved, record the decision in the sections
above and remove the question.

