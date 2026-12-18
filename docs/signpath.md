# SignPath Foundation application and setup

**Application status** — Not submitted. The current release is unsigned.

## Project details for the application

MemoryTray Plus is a free Windows desktop and taskbar memory monitor. It groups processes, shows changes in memory use and lets users review game-specific cleanup lists. Closing tasks requires explicit confirmation. The app can request elevation to inspect processes. It has no telemetry or bundled advertising. It uses the Windows .NET Framework compiler and operating system libraries.

- [Source](https://github.com/JungleYwl/MemoryTrayPlus) and [public releases](https://github.com/JungleYwl/MemoryTrayPlus/releases)
- [Maintainer and approval roles](../CODE_SIGNING_POLICY.md) and [privacy policy](../PRIVACY.md)
- Build command on Windows — `powershell.exe -NoProfile -File .\build.ps1 -Test`
- Expected artifact — one MemoryTrayPlus.exe at the archive root

## Before applying

Confirm a published OSI-approved license, MFA for all contributors with write access, a successful [hosted build](https://github.com/JungleYwl/MemoryTrayPlus/actions) and supporting evidence of project use. Review [Foundation terms](https://signpath.org/terms) and [apply as project owner](https://signpath.org/apply). Provide verified contact information privately. Approval is not guaranteed.

## After acceptance

1. Connect the approved project to [GitHub trusted builds](https://docs.signpath.io/trusted-build-systems/github). Install the SignPath GitHub App for this repository. Set the default artifact configuration to Authenticode-sign only MemoryTrayPlus.exe in the uploaded ZIP. Require manual release approval.
2. Create the GitHub environment `signpath-release` restricted to main. Store a submitter-only token as the environment secret `SIGNPATH_API_TOKEN`. Set environment variables `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG` and `SIGNPATH_POLICY_SLUG` from the approved project. Set `SIGNPATH_ENABLED` to `true` last.
3. Update the policy with the required Foundation credit after approval. Bump the app version and run Windows build and signing manually on main with signing enabled. Verify the request in SignPath before approving it.
4. Only use the verified-windows artifact from that run. Check the signer against the approved Foundation identity. Publish the EXE and SHA256SUMS.txt together and link the [code signing policy](../CODE_SIGNING_POLICY.md) from the release notes. The workflow has read-only permissions and cannot publish releases.
