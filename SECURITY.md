# Security and privacy

## Reporting a problem

Use the repository’s **Security → Report a vulnerability** option if available. Otherwise contact a maintainer privately. Include the version, operating system and steps using sample text. Never attach a real draft, recovery files, unredacted logs or credentials to a public issue.

## What the app accesses

Silent Typer sends keys to the active field. Check your shortcut and destination before starting. Avoid passwords or other sensitive fields. macOS requires Accessibility for external typing. Do not disable OS security controls to run an unfamiliar build.

Draft restoration and recovery can retain text on disk. Review Settings → Privacy to clear saved text or suspend saving for a private session. Diagnostics can include timing, session state and character counts. Review logs before sharing.

When enabled, startup and end-of-session update checks contact GitHub, including in private mode. GitHub sees the IP address and request time. The request contains no draft, clipboard content or destination. Disable automatic checks in Settings → About.

## Verification and recovery

Save your draft before approving a restart. The updater checks the stable tag, operating system, download host, size and SHA-256 supplied by GitHub. On Mac the production installer requires the canonical Applications path, matching Developer ID team, bundle identity, executable, both version fields and a successful Gatekeeper assessment. Development builds require manual replacement. GitHub and publisher access remain part of the trust boundary. A checksum alone cannot establish publisher identity.

Use a dedicated writable application folder. The updater keeps the previous copy in a sibling `.SilentTyper-*` folder as `Previous` (older Mac builds used `Previous.app`). If recovery is needed, quit Silent Typer, set aside the failed installation and restore the previous copy under the original name. Recheck Accessibility.

Treat [historical packages](docs/history.md) as archival material. Public history can retain original author metadata and older development artifacts even after removal from the current tree.
