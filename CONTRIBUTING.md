# Parallel development

Both developers start from independent clones. Use a partial clone to avoid downloading historical binaries.

```sh
git clone --filter=blob:none --sparse https://github.com/Silent-Typer/SilentTyper.git
cd SilentTyper
git sparse-checkout set src tests docs tools packaging .github
gh issue list
gh pr list
```

Search by keyword and confirm ownership before starting. One assignee per issue, one task per branch. Apply bug, enhancement or task, one priority label and in progress. Mark sensitive changes review:security. Use the issue number in branch and PR. For example, after claiming issue 42, developer A can use the following commands.

```sh
gh issue edit 42 --add-assignee @me --add-label "in progress"
git fetch origin
git worktree add -b feature/42-editor ../st-42 origin/main
cd ../st-42
```

Developer B can work independently on issue 43 in fix/43-recovery at ../st-43. Give each AI agent its own issue and worktree. Codex desktop should use its configured worktrees directory. Run builds inside that checkout. Do not share generated folders.

## Validate

Use the .NET SDK in global.json and Python 3. Run python3 tools/check.py and git diff --check. On Apple Silicon use Xcode command line tools. On Windows use PowerShell 7. Build outputs go under artifacts/VERSION. Move earlier local artifacts aside before rebuilding.

```sh
SILENTTYPER_SIGN_IDENTITY=- bash Build-Mac.command
dotnet run --project tests/Glacier.Smoke -c Release
```

```powershell
./Build-Windows.ps1
```

Both scripts run tests. CI restores locked dependencies with NuGet auditing and warnings as errors. The Windows test project also contains shared UI tests that run on Mac. Keep normal, Windows and Mac single-file publish locks separate. Use a disposable profile for interactive tests and keep the Mac display awake during launch checks.

## Submit

Stage only your files. Run git diff --cached --check. Commit, fetch origin and merge origin/main on your feature branch. For conflicts compare the base and both changes, integrate both intentions and add regression tests. Stop for a human decision on ambiguous conflicts. Run the tests again. Push with git push -u origin HEAD and open a PR into main with Closes #42. Follow AGENTS.md for AI work.

A maintainer other than the author reviews. For sensitive work request explicit maintainer sign-off on security and architecture before enabling auto-merge. Keep the head up to date. GitHub reruns CI after conflict resolution. With two contributors, prefer strict checks over a merge queue until simultaneous merges regularly invalidate builds.
