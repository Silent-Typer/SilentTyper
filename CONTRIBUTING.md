# Working on SilentTyper

Use one local repository folder per developer. Open the existing Silent-Typer folder in GitHub Desktop or your editor. Edit the current app under src and run tests under tests. Build scripts write to artifacts inside the same folder. Find older builds in [the archive](docs/history.md). Keep packaged binaries out of the source tree.

## Everyday changes

1. Check the current branch and changes. Fetch origin and update main before starting new work in a clean checkout.
2. For a pull request, create a short-lived branch in this folder. In GitHub Desktop use Current Branch → New Branch. If you already edited files on main, choose to bring the changes to the new branch.
3. Review the diff, test, commit and publish the branch. Open a pull request into main. Once merged, switch back to main, pull and delete the merged task branch.

For a clean checkout, the terminal equivalent of starting work on issue 42 is

```sh
git status
git switch main
git pull --ff-only
git switch -c feature/42-editor
```

When collaborating, search open issues and pull requests first. Link the issue, assign one owner and flag sensitive changes for maintainer review. Coordinate overlapping files before editing. Run one task at a time in each checkout. Release preparation uses the same folder.

## Validate

Use the .NET SDK in global.json and Python 3. Run `python3 tools/check.py`, `python3 -m unittest discover -s tests -p test_release.py` and `git diff --check`. The release tests use temporary fixture packages and mock GitHub responses. On Apple Silicon use Xcode command line tools. On Windows use PowerShell 7. Build outputs go under artifacts/VERSION. Move earlier local artifacts aside before rebuilding.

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
