# Working on SilentTyper

## Coordinate before editing

- Read CONTRIBUTING.md and check git status before editing. Work in the existing Silent-Typer folder. Keep release preparation, testing and packaging in that same checkout. Do not create sibling folders, worktrees or extra clones unless the user explicitly requests them.
- For shared work, check open issues and PRs for overlapping assignments. Coordinate changes before editing the same files. Use an existing task branch when applicable. Use a short-lived branch in this folder when submitting a PR. Never switch away from someone else's changes, reset, clean, force-push, delete unrelated work or disable functionality without authorization.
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
