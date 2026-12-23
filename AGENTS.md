# AGENTS.md

PowerShell 7 source tree: C# engine on .NET plus PowerShell-script tests and native shims.
Everything is driven through `build.psm1`; run it in **pwsh** (PowerShell 7) with `-NoProfile`, from repo root.

Deeper docs (not duplicated here): `.github/CONTRIBUTING.md`, `docs/building/` (`windows-core.md`, `linux.md`, `macos.md`),
`docs/testing-guidelines/testing-guidelines.md`, `docs/dev-process/coding-guidelines.md`,
`docs/dev-process/breaking-change-contract.md`, `docs/dev-process/resx-files.md`, `docs/git/`.
Note: `docs/building/windows-core.md` still says `net6.0`/`powershell`; the real target framework is `net11.0`
and the Windows host project is `src/powershell-win-core`. Some docs reference removed test files (e.g. `XmlAdapter.Tests.ps1`).

## Setup

- .NET SDK **11.0.100** exactly (`global.json`); `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `LangVersion=preview`, target `net11.0`.
  Install with `Start-PSBootstrap -Scenario DotNet` (user-local SDK; `Find-Dotnet` auto-prepends it to `PATH`:
  `%LOCALAPPDATA%\Microsoft\dotnet` on Windows, `~/.dotnet` on Unix). CI also runs `Start-PSBootstrap -Scenario Tools`.
- NuGet: repo `nuget.config`/`src/Modules` default feeds need auth; use `-UseNuGetOrg` on `Start-PSBuild`/`Start-PSPester`
  or `Switch-PSNugetConfig -Source Public`.
- **Git tags are required**: version is derived from `git describe`. Run `Sync-PSTags -AddRemoteIfMissing`;
  clone with full history/tags (CI checks out `fetch-depth: 1000`).
- Ready-made agent env: `.github/workflows/copilot-setup-steps.yml`
  (`Switch-PSNugetConfig -Source Public`, `Start-PSBootstrap -Scenario DotNet`, `-Scenario Tools`, `Sync-PSTags`, `Find-Dotnet -SetDotnetRoot`);
  VS Code `.devcontainer` also exists (note its base-image name says `.NET Core 6.0`; `Start-PSBootstrap` still provisions SDK 11.0.100).

## Build

```powershell
Import-Module ./build.psm1
Start-PSBuild                       # dotnet publish; Debug default
```

- `-Clean` runs `git clean -fdX` first — deletes untracked/ignored files; `-Restore` forces NuGet restore.
- `-PSModuleRestore` (default on in the `Default` parameter set) restores built-in Gallery modules; `-NoPSModuleRestore` to skip.
- `-SMAOnly` rebuilds only `System.Management.Automation.dll` for quick engine iteration.
- `-SkipExperimentalFeatureGeneration` when parser/compilation changes would break the post-build step that runs the built `pwsh`.
- `-SkipRoslynAnalyzers`, `-UseNuGetOrg`, `-CI` (restores Pester), `-ReleaseTag vX.Y.Z[-preview.N|-rc.N]`, `-Configuration Debug|Release|CodeCoverage|StaticAnalysis`, `-Runtime <RID>`.
- Output executable: `Get-PSOutput`; run it via `& (Get-PSOutput)`; `Start-DevPowerShell` opens a session on the build output.
  Default Windows path: `src/powershell-win-core/bin/Debug/net11.0/win7-x64/publish/pwsh.exe`. Options are kept in-session (`Get-PSOptions`);
  `Save-PSOptions`/`Restore-PSOptions` persist `psoptions.json`; `Start-PSBuild -PSOptionsPath <file>` writes it during build.
- CI equivalent in `tools/ci.psm1`: `Invoke-CIInstall` → `Invoke-CIBuild` (Release; `Sync-PSTags`; **`Get-PesterTag` gate**; `Save-PSOptions`)
  → `Invoke-CITest`/`Invoke-CIxUnit` → `Invoke-CIFinish`. Local full CI: `Invoke-CIFull`. There is no separate lint command; the build enforces style.

## Layout

- `src/System.Management.Automation` — engine (`engine/`, `CoreCLR/`, `namespaces/`, `FormatAndOutput/`, `resources/*.resx`, `SourceGenerators/`, `gen/SourceGenerated`).
- `src/Microsoft.PowerShell.ConsoleHost` — host; `src/powershell*` — `pwsh` shims; `src/powershell/Program.cs` calls ConsoleHost `Start`;
  host projects `src/powershell-win-core`, `src/powershell-unix`. `src/Microsoft.PowerShell.Commands.*`, `src/Microsoft.PowerShell.Security`, `src/Microsoft.PowerShell.SDK`.
- `src/Modules/{Shared,Unix,Windows}` — built-in modules; `src/libpsl-native`, `src/powershell-native` — native; `src/ResGen`, `src/TypeCatalogGen` — codegen tools.
- `build.psm1` — build module; `tools/ci.psm1`, `tools/packaging`, `tools/buildCommon`; `test/powershell` (Pester), `test/xUnit`, `test/common`, `test/tools`.
- `PowerShell.sln`, `PowerShell.Common.props`, `Analyzers.props`, `.globalconfig`, `.editorconfig`, `Settings.StyleCop`, `stylecop.json`, `nuget.config`.

## Generated code (don't hand-edit; regenerate)

- Resources: edit `.resx` as plain text (don't let VS generate `.cs`); `Start-PSBuild -ResGen` or `Start-ResGen` regenerates strongly-typed bindings (`src/ResGen`).
  Error/UI strings belong in `.resx` for localization. See `docs/dev-process/resx-files.md`.
- `Start-PSBuild -TypeGen` or `Start-TypeGen` regenerates `src/System.Management.Automation/CoreCLR/CorePsTypeCatalog.cs` (`src/TypeCatalogGen`).
- Roslyn source generators run during build; `gen/SourceGenerated` is wiped and rebuilt.

## Testing

- Pester (needs a built `pwsh`): `Start-PSPester`. Defaults `-Tag CI,Feature`, `-ExcludeTag Slow`. Run under `pwsh -noprofile`; tests fail if environment is customized.
  - Single file/dir: `Start-PSPester -Path test/powershell/engine/Api/Serialization.Tests.ps1`; or `test/powershell/<Area>`.
  - Builds test tools unless `-SkipTestToolBuild`; `-ThrowOnFailure`; `-PassThru`; `-ExperimentalFeatureName`; `-IncludeCommonTests`; `-IncludeFailingTest`.
  - Windows admin tests tagged `RequireAdminOnWindows` (auto-excluded when unelevated; `-Unelevate`); Unix `RequireSudoOnUnix` (`-Sudo`); non-CI `Feature`/`Scenario`.
- xUnit: `Start-PSxUnit` (`dotnet test` in `test/xUnit`, `-Filter`, `-DebugLogging`; sequential because tests mutate `config.json`); requires built output.
- **Every `Describe` block must have exactly one priority tag among `CI`, `Feature`, `Scenario`** (plus optional `Slow`, `RequireAdminOnWindows`, `RequireSudoOnUnix`;
  static string tags only); enforced by `Get-PesterTag`, failing CI. `Slow` for >1s tests. CI runs `CI`-tagged; `[Feature]` first line of latest commit also runs `Feature`; `[Package]` for packaging. `test/common` not run by default.
- New/changed behavior needs tests; place Pester tests with the module/area under `test/powershell`, xUnit in `test/xUnit`.
- `docs/testing-guidelines/WritingPesterTests.md`, `docs/testing-guidelines/testing-guidelines.md`.

## Code style & contribution constraints

- Follow surrounding style; don't reformat unrelated code; style-only changes separate. `.editorconfig`, `.globalconfig`, `Settings.StyleCop` + StyleCop.Analyzers + documentation analyzers; warnings are errors.
- C#: 4-space, braces on own line, `_camelCase` private/internal fields, `s_` static, `t_` thread-static, `PascalCase` members, `nameof`, `using` outside namespace, explicit visibility; XML doc comments on public APIs.
  No new `CORECLR`/`!CORECLR`; `UNIX` for platform `#if`; avoid new P/Invoke; avoid LINQ in hot paths; prefer `for/foreach`, `StringBuilder`, `TryGetValue`, `StringComparison` overloads. See `docs/dev-process/coding-guidelines.md`.
- New files need header `// Copyright (c) Microsoft Corporation.` + `// Licensed under the MIT License.` (or `#` for `.ps1`/`.psm1`; new `.psd1` sets `Author="PowerShell"`, `Company="Microsoft Corporation"`, `Copyright="Copyright (c) Microsoft Corporation."`).
- PowerShell scripts: `Set-StrictMode -Version 3.0`, copyright header, 4-space. Markdown: `.markdownlint.json`, `.spelling`, semantic linefeeds; CI spell/link checks.
- Public-contract changes require `docs/dev-process/breaking-change-contract.md` compliance; new cmdlets/features need an RFC; user-facing changes need docs; security-sensitive code has `.github/CODEOWNERS` review. Contributors need a signed CLA.
- Env note: `POWERSHELL_TELEMETRY_OPTOUT`, `DOTNET_CLI_TELEMETRY_OPTOUT`, `DOTNET_NOLOGO` are set by test harness/CI; tests run with `-NoProfile` and adjusted execution policy on Windows.

## Git

- Branch off `master`, never commit directly to `master`; PRs target `master`. Keep commits single complete changes; imperative subject ≤50 chars, wrap body at 72; no rebase of others' history; squash-merge typical.
- **When committing: never `git push`. When committing: always add yourself as a co-author** via a `Co-authored-by:` trailer.
