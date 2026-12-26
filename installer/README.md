# Team Bar installer and updates

Team Bar has one Windows x64 package. It includes the desktop app, the .NET 10 runtime, and its native dependencies. It runs locally without an account. The installer uses the same app and upgrade identity whether you sign the package or build it unsigned for local testing.

## Build the installer

### Development release numbering

The next unpublished release is **0.1.0-beta.46**. Keep that version and file version **0.1.0.46** for every local test installer until the user explicitly asks to publish release 46. Revise the same release-history entry as the implementation changes, following the review below. Give each candidate its own output folder and fresh verification receipts. Keep the last verified candidate intact until its replacement passes verification, then follow [post-build cleanup](#post-build-cleanup).

Advance the release number only after publication. Do not create public tags or GitHub releases for intermediate test builds, and do not replace an already published release. When publishing, use the exact source and installer from the approved candidate, then update this paragraph to the next unpublished number.

An explicitly requested patch release may append a patch number, such as **0.1.0-beta.40.1**, without advancing the next development release. Include the changes the user selects: release 40.1 includes the complete current testing build. The 40.1 patch retains Windows file version **0.1.0.40**; its informational version, installer AppVersion and update comparisons use **0.1.0-beta.40.1**. This preserves ordering before release 41. Release 40 and earlier require a direct download for patch releases because their updater only accepts whole-number beta tags.

Use PowerShell 7.4+, a .NET 10 SDK and Inno Setup 6.7.4 or newer. Provide the directory containing the maintained native DLLs and the directory containing their Microsoft-signed C++ redistributable dependencies. Use a fresh output directory.

```powershell
$candidate = Join-Path 'artifacts' ('team-bar-release-' + [guid]::NewGuid().ToString('N'))
./tools/publish-team-bar-release.ps1 -Version 0.1.0 -FileVersion 0.1.0.0 `
  -NativeDirectory ./artifacts/team-bar-api-input `
  -NativeRuntimeDirectory $nativeRuntimeDirectory `
  -DotNetPath ./artifacts/toolchain/dotnet/dotnet.exe `
  -OutputDirectory $candidate

./installer/Build-Installer.ps1 -Unsigned `
  -PayloadDirectory "$candidate/payload" `
  -ReadinessPath "$candidate/release-readiness.json" `
  -IsccPath ./artifacts/toolchain/InnoSetup6/ISCC.exe `
  -DotNetPath ./artifacts/toolchain/dotnet/dotnet.exe `
  -OutputDirectory "$candidate/setup"
```

The output is `TeamBar-<version>-win-x64-Setup.exe`. The build checks the exact inventory, hashes, native dependencies, application identity, and artwork. The installed entry points exclude developer diagnostics, test controllers, and personal data. Building locally leaves installed programs and desktop shortcuts untouched.

Payload publishing and installer compilation both run `Test-ReleaseInputCompatibility.ps1` against the compiled app and both packaged input DLLs. It verifies that custom Live folders remain selectable for hotkeys and that each DLL accepts those installations while rejecting Beta and invalid metadata. It opens two isolated custom-folder fixture processes through each production memory reader and checks permission, channel, and executable-path rejection. These fixtures never load EverQuest or send input. It also requires built-in item and spell icons to render and spell names to be searchable with no local EQ folder. An older app, native pair, or missing icon pack fails before the installer compiler runs, even with an old readiness file or an unsigned build. Each installer build keeps a fresh compatibility report outside the payload; the unsigned build receipt records that report's hash. The check uses local fixtures and sends no game input.

### Post-build cleanup

Cleanup is the last step of every local build, retry and release. Record the output paths and reused inputs as you go. Wait for builds, tests, packaging and their helpers to exit before removing files.

1. **Clean temporary outputs on every attempt.** Remove generated staging copies, compiler intermediates, disposable test fixtures and duplicate downloads once they are no longer needed. If a run fails or is canceled, keep the diagnostics needed to investigate and leave the last verified build intact.
2. **Keep the newest verified local candidate.** Retain its exact source or revision, installer, payload, release notes, manifests, hashes, compatibility reports and verification receipts together. A compile-only run cannot supersede an installer. Preserve any candidate still under test, approved for publication or explicitly requested for retention.
3. **Retire superseded builds.** After the replacement passes its required checks, remove older local installers, payloads, duplicate runtime copies and generated build outputs. Check for shared dependencies first. Keep native libraries, runtime inputs and test helpers still referenced by the build process, even inside an older candidate folder.
4. **Limit removal to known generated files.** Preview the paths and sizes first. Resolve each path inside this workspace's `artifacts/` directory and skip links, junctions, worktrees, repositories and anything of uncertain origin. Preserve source, toolchains, backups, profiles, personal settings and the launchers under `builds/`. Leave installed applications, published releases and update feeds untouched.
5. **Verify and report.** Check the retained installer and payload against their recorded hashes and confirm required build inputs are still present. Report the space reclaimed and any files skipped. Retry deferred cleanup on the next build.

### Release history

Interactive Setup displays a scrollable **Release history** page before installation, including when someone starts an update from Team Bar. The newest version appears first. The notes are embedded in Setup, so they are available offline.

For each release, add a `## <version>` heading and a short bullet list above the previous entry. Use that section for the GitHub release notes. The build formats the history for the Windows wizard automatically. [Edit the release history](release-history.md)

After every change within an unpublished release, review its entire release-history entry against the current implementation. Update or remove claims affected by the change, consolidate overlapping bullets, and check that configuration locations, defaults, limitations and supported behavior are still accurate. The entry describes what users will receive compared with the previous published release; it is not a chronological development log. If a feature is added and then replaced or removed before publication, describe only its final behavior. Keep internal regression results and candidate-build details in verification records rather than user-facing notes. A change with no effect on the notes still requires this review, but not an artificial new bullet.

Repeat the review before exporting a candidate source tree, building an installer or publishing. Published release entries stay unchanged unless explicitly correcting a historical error. Setup embeds the notes at build time. To deliver revised notes, build a new candidate with the current release number and follow the same verification and cleanup steps. GitHub notes must come from the same reviewed entry as the installer being published.

The installer’s `notices` directory contains the licenses and third-party notices supplied by the exact .NET Core and Windows Desktop runtime packs selected for this release. Their contents are included in the signed file inventory.

## Installations and data

New installations use `%LOCALAPPDATA%\Programs\Team Bar`. Per-user data lives in `%LOCALAPPDATA%\TeamBar\team-bar`.

- Setup upgrades an existing standard installation in place. If a machine only has the older **Team Bar Internal QA** installation registered, Setup adopts that registration and existing program directory, installs Team Bar, and updates its Start menu entry. Keeping the existing program directory preserves the absolute paths of its native dependencies.
- When the standard data directory is absent, Setup stages a verified copy of the old profiles, spell overlays, preferences and optional EQTradeskills contribution settings before the installed app checks them. Existing standard data takes precedence. The original files remain in `%LOCALAPPDATA%\TeamBar-QA\team-bar`. Settings also provides explicit profile import.
- If Windows lists both old editions, remove **Team Bar Internal QA** through Installed apps and then upgrade **Team Bar**. The old uninstaller retains personal data. Setup checks for this case before writing files.
- Leave Team Bar running when you start Setup. Setup asks the installed copy to save and exit before updating its files. If Setup asks you to close an older or unresponsive copy, choose **Exit Team Bar** in its tray menu and retry. You can keep EverQuest running for managed-only updates. If Setup reports a native component change, close EverQuest before retrying.

Setup records a verified backup in `%LOCALAPPDATA%\TeamBar\install-backups`. It validates the installed file hashes, starts the installed health check, then retires previously inventoried obsolete files. If the health check fails, it restores the previous binaries. When Setup reports an interrupted update, close Team Bar and recover the verified binary inventory using the recorded target directory.

```powershell
./installer/Restore-InstallerBackup.ps1 -BackupDirectory $reportedBackup `
  -ExpectedInstallDirectory $installedDirectory -ConfirmBinaryRestore
```

## Test in-app beta updates with an unsigned installer

Use `-GitHubReleaseNotices -Channel beta` when publishing the app payload, then build its installer with `-Unsigned`. Team Bar checks the public EverQuestTeamBar repository for newer numbered prereleases. When the user accepts an update, Team Bar downloads the versioned installer and verifies its size and GitHub-provided SHA-256 digest before launching Setup.

1. Install a baseline built with in-app download support. The already-released beta.4 and beta.5 use **View release on GitHub** for the upgrade to that baseline.
2. Build the next numbered beta with the same options. Push the matching tag, for example `v0.1.0-beta.7`. Windows checks create a draft prerelease. Attach the matching `TeamBar-0.1.0-beta.7-win-x64-Setup.exe` before publishing it.
3. Open the baseline with automatic checks enabled. Choose **Skip this version**, then reopen Team Bar and confirm the skipped release stays quiet. A later version should prompt again.
4. In **Settings → General → Updates**, choose **Check for updates** to revisit the skipped release. Choose **Download and install** and let Setup finish. Reopen Team Bar and confirm the installed version.

## Signed releases and automatic updates

For a signed release, sign the native DLLs before publishing. To enable verified installer downloads, provide `-ReleaseFeedBaseUrl`, `-ReleaseManifestSignerSha256`, and the appropriate `-Channel` when publishing. Sign the final TeamBar.exe and TeamBar.dll and update their recorded inventory hashes. Record passing release checks and their hashed evidence in the readiness file.

Invoke Build-Installer.ps1 with the same payload, readiness file, ISCC and output arguments, then supply `-SignToolPath`, `-PublisherThumbprint`, `-ManifestSignerThumbprint`, `-Channel`, `-DownloadBaseUrl`, and `-ReleaseNotesPath`. The signed build produces the installer, `manifest.json`, and its detached `manifest.json.p7s` signature. The client authenticates the manifest before verifying the installer's publisher, size and hash. Use Test-DownloadedRelease.ps1 against the independently pinned manifest signer before publication.

### Publish a beta update through GitHub

1. In the public repository’s **Settings → Pages**, select **GitHub Actions** as the build source. The beta workflow deploys the entire Pages site. Use a site dedicated to this feed. [GitHub Pages workflow setup](https://docs.github.com/en/pages/getting-started-with-github-pages/using-custom-workflows-with-github-pages)
2. Append `updates/beta/` to the configured Pages site address. A project site normally uses `https://<owner>.github.io/<repository>/updates/beta/`. For a custom domain, use the address shown in Pages settings. Set `-ReleaseFeedBaseUrl` and `-DownloadBaseUrl` to this same address, including the trailing slash, and use `-Channel beta` for both build steps.
3. Under **Settings → Secrets and variables → Actions → Variables**, set `BETA_MANIFEST_SIGNER_SHA256` to the metadata certificate fingerprint supplied to `-ReleaseManifestSignerSha256`. The workflow verifies existing signatures using this public fingerprint. Keep signing keys with the release signer.
4. Push a numbered beta tag such as `v0.1.0-beta.1`. After the Windows checks pass, the workflow opens a draft prerelease for that tag. Attach the signed installer, `manifest.json`, and `manifest.json.p7s`, review the release notes, then publish it. The Pages feed serves the highest signed beta by semantic version. Installer-only prereleases use the GitHub release channel. Publishing a partial signed bundle fails the Pages check. Older installers remain available while their signed metadata is valid, so a client midway through an update can finish.
5. In **Actions → Publish verified beta update feed**, check that the `deploy` job succeeded. The manifest is served at `updates/beta/manifest.json`. For an existing release, running the workflow manually revalidates its assets. Metadata expires after seven days by default, with a maximum of 30 days. Publish a fresh signed release or renew its signed metadata before expiry.

To verify the exact Pages files locally, run the staging command on Windows with the same independently configured fingerprint and the base site address. Use a new output directory for each run.

```powershell
./installer/Stage-BetaUpdateFeed.ps1 -Version '0.1.0-beta.1' -ReleaseDirectory $signedArtifacts `
  -SiteBaseUrl $pagesSiteUrl -ManifestSignerSha256 $trustedFingerprint -SiteDirectory $newOutputDirectory
```

## Verification

Test-ReleaseIcons.ps1 verifies the executable, installer and tray artwork. Test-ReleaseCredentialExclusions.ps1 exercises payload exclusions. Test-InstallerInputCompatibility.ps1 checks that an old folder-restricted payload stops before compilation and a supported payload reaches a compiler probe, without creating or running an installer. Its optional `MissingIconsPayloadDirectory` and `MissingIconsReadinessPath` inputs verify missing-icon rejection. `RestrictedReadersPayloadDirectory` and `RestrictedReadersReadinessPath` verify that beta.21 passes sender/icon checks but fails actual custom-folder reader opening. Test-InstallerRecovery.ps1 checks backup restoration. Test-InstallerTransactions.ps1 compiles isolated fixture installers for first install, upgrade, rollback, native-file protection, and legacy data import. These use a fixed workspace target and synthetic data. A clean Windows machine is still needed for end-to-end release acceptance.
