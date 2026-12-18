---
description: 'Pipelines: current EarlyAccessFeed defaults, source-locale-only PDP edits, build-required module versions, synchronized localization locks and metadata placeholders'
name: pipelines-guidelines
applyTo:
  - ".pipelines/**"
---

# Pipelines Guidelines

---
# GL-001
  - Title: Use the EarlyAccessFeed supported by the target branch
  - Category: Configuration
  - Area: YAML
  - Risk: High
  - State: Enabled

#### Keywords

['pipeline parameters', 'early-access feed', 'default value', 'feed version', 'yaml configuration']

#### Issue Description

Build and release pipeline templates must default the EarlyAccessFeed parameter to a feed supported by the target branch. A mismatched default can cause builds to restore from or publish to the wrong product-version feed.

#### Detection Instructions

- **It is a violation** when a YAML pipeline parameter named `EarlyAccessFeed` defaults to a feed that is unsupported for the target branch.
- For the reviewed `master` pipeline generation, the required default is `net11`.
- A release branch's supported feed is not a violation merely because it differs from the current `master` default.
- Check every duplicated declaration of `EarlyAccessFeed` within the target branch; updating only one declaration is still a violation.

#### Correction Instructions

Verify which feed is supported by the target branch, then update every relevant `EarlyAccessFeed` declaration to that value while preserving the parameter name and string type. For the reviewed `master` pipeline generation, use `net11`; retain a release-specific feed when that branch requires it.

#### Additional Information

Pipeline parameters are often repeated in entry-point pipelines and reusable templates. Keep their defaults synchronized within the target branch so behavior does not depend on which entry point is used. Do not apply a `master` default mechanically to a release branch.

#### Examples

#### Violation on `master` when `net11` is required
```yaml
- name: EarlyAccessFeed
  type: string
  default: 'net10'
```

#### Correct on `master`
```yaml
- name: EarlyAccessFeed
  type: string
  default: 'net11'
```

---
# GL-005
  - Title: Edit only the source-locale PDP file
  - Category: Code Organization
  - Area: XML
  - Risk: Medium
  - State: Enabled

#### Keywords

['source locale', 'localization pipeline', 'pdp metadata', 'generated translations', 'en-us', 'localized files']

#### Issue Description

Localized `PDP.xml` files are generated and maintained by the localization pipeline. Editing them manually duplicates automation work and can introduce translation drift or generated-file conflicts.

#### Detection Instructions

- **It is a violation** when a product-description change manually edits non-source-locale `PDP.xml` files such as `de/PDP.xml`, `fr/PDP.xml`, or `ja/PDP.xml`.
- For this repository, the manually maintained source file is `en-US/PDP.xml`.
- It is not a violation when localized files are updated by the localization pipeline or when an explicitly documented localization repair requires generated output to be checked in.

#### Correction Instructions

Apply the product-description change only to `en-US/PDP.xml`. Revert manual changes to other locale copies and allow the localization pipeline to generate them.

#### Additional Information

Keeping a single manually edited source locale ensures that translations are generated consistently and localization ownership remains clear.

#### Examples

#### Violation
```text
Modified: en-US/PDP.xml
Modified: de/PDP.xml
Modified: fr/PDP.xml
Modified: ja/PDP.xml
```

#### Correct
```text
Modified: en-US/PDP.xml
# Other locale files are left for the localization pipeline.
```

---
# GL-008
  - Title: Install only the module version required by the build
  - Category: Build and Compilation
  - Area: PS1
  - Risk: Medium
  - State: Enabled

#### Keywords

['module installation', 'required version', 'redundant dependency', 'powershellget', 'pipeline setup', 'version selection']

#### Issue Description

Installing an older module version in addition to the version actually required by the build adds time, creates ambiguous version resolution, and can hide dependency-selection problems.

#### Detection Instructions

- **It is a violation** when a pipeline installs `Az.Accounts` version `5.5.2` even though the documented requirement is version `5.5.4` and no test or task explicitly requires `5.5.2`.
- **It is a violation** when multiple versions are installed solely because one was previously observed as the latest version.
- It is not a violation when compatibility tests intentionally exercise multiple versions and each installation is documented.

#### Correction Instructions

Remove the unnecessary `Install-Module` call for the older version. Install only the required version, or omit explicit installation if the correct version is already provided and reliably selected.

#### Additional Information

Use `-RequiredVersion` when deterministic resolution is necessary. Diagnostic module listing does not justify installing an extra version.

#### Examples

#### Violation
```powershell
Install-Module Az.Accounts -RequiredVersion 5.5.2 -Force
Install-Module Az.Accounts -RequiredVersion 5.5.4 -Force
```

#### Correct
```powershell
Install-Module Az.Accounts `
    -Repository $repositoryName `
    -RequiredVersion 5.5.4 `
    -Scope CurrentUser `
    -Force `
    -ErrorAction Stop
```

---
# GL-015
  - Title: Keep localization lock annotations synchronized with metadata placeholders
  - Category: Configuration
  - Area: XML
  - Risk: High
  - State: Enabled

#### Keywords

['localization placeholders', 'locked tokens', 'release notes', 'app description', 'localization comments', 'version token']

#### Issue Description

Localization metadata comments must lock every non-translatable placeholder used in their associated text and must not claim that removed placeholders are present. The version placeholder also belongs in the intended metadata field rather than being duplicated in release notes.

#### Detection Instructions

- **It is a violation** when `___VERSION___` appears in the `App_Description` text but its `_locComment_text` does not contain `{Locked=___VERSION___}`.
- **It is a violation** when the `App_ReleaseNotes` localization comment contains `{Locked=___VERSION___}` after the release-notes text has been changed to contain only `___CHANGELOGLINK___`.
- **It is a violation** when `___CHANGELOGLINK___` appears without `{Locked=___CHANGELOGLINK___}`.
- It is not a violation when every placeholder present in the localized value has exactly the required corresponding lock annotation.

#### Correction Instructions

Place `Version: ___VERSION___` in the description field when required and add `{Locked=___VERSION___}` to that field's localization comment. Keep release notes limited to `Changelog: ___CHANGELOGLINK___` and remove the obsolete version lock there. Preserve the changelog-link lock.

#### Additional Information

Locked tokens protect build-time placeholders from being translated or altered. The lock list must describe the actual text immediately associated with the localization comment.

#### Examples

#### Violation
```xml
<Description _locID="App_Description">
  <!-- _locComment_text="{MaxLength=10000} {Locked=Windows} App Description" -->Version: ___VERSION___
</Description>
<ReleaseNotes _locID="App_ReleaseNotes">
  <!-- _locComment_text="{Locked=___VERSION___}{Locked=___CHANGELOGLINK___}" -->Changelog: ___CHANGELOGLINK___
</ReleaseNotes>
```

#### Correct
```xml
<Description _locID="App_Description">
  <!-- _locComment_text="{MaxLength=10000} {Locked=___VERSION___}{Locked=Windows} App Description" -->Version: ___VERSION___
</Description>
<ReleaseNotes _locID="App_ReleaseNotes">
  <!-- _locComment_text="{MaxLength=1500} {Locked=___CHANGELOGLINK___} App Release Note" -->Changelog: ___CHANGELOGLINK___</ReleaseNotes>
```
