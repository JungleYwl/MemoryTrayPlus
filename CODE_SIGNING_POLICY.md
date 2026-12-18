# Code signing policy

**Status** — Releases through v1.1.0 are unsigned. SignPath Foundation approval is pending application. A SHA-256 checksum checks file integrity and does not identify a publisher.

## Roles

[JungleYwl](https://github.com/JungleYwl) maintains and reviews the source and is the designated release approver for this single-maintainer project. Signing requires manual approval. Everyone with repository or signing privileges must use multi-factor authentication.

## Release process

1. Review the commit, dependency changes, workflow and version. Use a new version for every release.
2. Build from the reviewed main branch on GitHub-hosted Windows infrastructure. Retain the run and artifact identifiers. Pull requests cannot request release signatures.
3. Once onboarded, submit the build artifact to SignPath. The approver checks its repository, commit, workflow, test results and intended release before authorizing signing in SignPath.
4. Verify Windows Authenticode trust, publisher, timestamp and version. Generate SHA-256 from the signed file. A failed or rejected request stops the release.
5. Publish the verified EXE and checksum together with a link to this policy. Confirm the downloaded file matches. Never replace an earlier release silently.

[Privacy policy](PRIVACY.md) · [Build and signing guide](docs/signing.md) · [SignPath Foundation](https://signpath.org/)
