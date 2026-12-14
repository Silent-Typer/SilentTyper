# Working on SilentTyper

## Coordinate before editing

- Read CONTRIBUTING.md. Search open issues and PRs, including other branches touching the same files. Claim one unassigned issue, set one assignee, apply in progress and link the branch. Never claim another person's task. If you cannot post, ask the maintainer to coordinate.
- Fetch origin. Create a fresh branch from origin/main for each task. Use feature/123-description, fix/123-description or experiment/123-description. Use one worktree per active branch. Check git status before editing. Never reset, clean, force-push, switch someone else's checkout, remove unrelated changes or disable existing functionality without explicit authorization.
- Keep commits focused and imperative. Stage by path. Never push main directly. Publish branches, PRs, tags and releases only with permission.

## Architecture and safety

- src/Shared-Engine owns scheduling and session state. Keep it deterministic and independent of Avalonia. src/Shared-UI owns views, view models and services. Isolate OS calls in Mac-Only and Windows-Only. Preserve native window behavior, emergency stop, target validation, Accessibility checks, pause, private mode and draft recovery.
- Follow nearby C# style, nullable types and asynchronous cancellation. Keep UI work on the UI thread, keep network and file operations off it, and dispose owned resources. Prefer framework APIs. Manage dependencies centrally with reviewed lock changes.
- Never type into a real user's document during tests. Use fake services and isolated data. Never log drafts, clipboard contents, window titles, tokens, user paths or machine identifiers. Sanitize screenshots. Keep credentials out of commits, CI output and untrusted PR workflows.
- Updates must be opt-in per version and per attempt. No unattended installs, feed-supplied commands, arbitrary redirects, downgrades or weakening of verification. Treat updates, signing, input injection, permissions, data storage and workflow changes as sensitive.

## Validation and review

- Use the pinned SDK and the commands in CONTRIBUTING.md. Add a failing regression case before fixing a bug. Run relevant native tests and report untested platforms. Keep both builds green. Never bypass checks or grant agents admin tokens.
- Merge origin/main into your branch. For conflicts inspect the common ancestor, both diffs and each issue. Preserve both intended behaviors, add coverage for their interaction and rerun checks. Never choose one side wholesale. Ask a human to resolve unclear behavior or architecture.
- Open a focused PR using the template with Closes #123, test evidence, privacy impact and rollback. Request the other maintainer for security-sensitive or architectural work. Agents cannot approve themselves or resolve human review threads on their own. Only use auto-merge after review and CI.
- VERSION controls builds. Only release maintainers bump stable major.minor.patch and tag reviewed main per docs/RELEASING.md. Never edit historical version directories, reuse published tags or commit generated apps.
