---
description: 'Changelog entries: grammatical action phrases, exact code-formatted identifiers, removal of automation-managed blocks, valid `<details>` summaries with accurate SDK versions'
name: changelog-guidelines
applyTo:
  - "CHANGELOG/**"
---

# CHANGELOG Guidelines

---
# GL-011
  - Title: Use grammatically complete action phrases in changelog entries
  - Category: Documentation
  - Area: Markdown
  - Risk: Low
  - State: Enabled

#### Keywords

['changelog wording', 'grammar', 'action phrase', 'release notes', 'prepending', 'readability']

#### Issue Description

Changelog entries are user-facing documentation and must use grammatically correct action phrases. Missing articles or malformed verb phrases reduce clarity.

#### Detection Instructions

- **It is a violation** when the changelog phrase reads `when prepend to PATH`.
- For this scenario, the required wording is `when prepending to PATH`.
- It is not a violation when a different grammatically complete phrase conveys the same behavior, such as `when adding the installation directory to PATH`.

#### Correction Instructions

Proofread each entry as a complete bullet phrase and correct verb forms, articles, capitalization, and punctuation without changing the technical meaning.

#### Additional Information

Release notes may be consumed independently of the pull request, so they should be understandable without implementation context.

#### Examples

#### Violation
```markdown
- Handle MSIX installation specially when prepend to PATH (#28091)
```

#### Correct
```markdown
- Handle MSIX installation specially when prepending to PATH (#28091)
```

---
# GL-012
  - Title: Preserve exact identifier spelling and code formatting in changelogs
  - Category: Documentation
  - Area: Markdown
  - Risk: Medium
  - State: Enabled

#### Keywords

['identifier spelling', 'inline code', 'method names', 'command names', 'parameter names', 'html code tags', 'changelog']

#### Issue Description

Method, command, parameter, package, and API names in release notes must retain their exact spelling and be formatted as code. Adding or removing hyphens can change a method name into an apparent PowerShell command.

#### Detection Instructions

- **It is a violation** when the method name `GetImportModuleCommand` is written as `Get-ImportModuleCommand`.
- **It is a violation** when the command `Show-Command`, parameter `-FetchExternalReference`, expression `ForEach()`, or package names such as `Microsoft.PowerShell.Native` appear as unformatted prose in Markdown.
- **It is a violation** when identifiers inside changelog HTML lists are not wrapped in `<code>...</code>`.
- It is not a violation when ordinary product prose is left unformatted.

#### Correction Instructions

Verify every identifier against its declaration or public syntax. Use backticks in Markdown bullets and `<code>` elements inside HTML list items. Preserve punctuation, parentheses, hyphens, and casing exactly.

#### Additional Information

Determine whether a referenced symbol is a method or a command before formatting it. PowerShell commands commonly use verb-noun hyphenation, while .NET method names do not.

#### Examples

#### Violations
```markdown
- Add Get-ImportModuleCommand method and restriction check in ShowCommand
- Require -FetchExternalReference for Test-Json
```

```html
<li>Update Microsoft.PowerShell.Native package version</li>
```

#### Correct
```markdown
- Add `GetImportModuleCommand` method and session restriction check in `Show-Command` (#28088)
- Require `-FetchExternalReference` to resolve external `Test-Json` schema references (#28205)
- Protect `ForEach()` property assignment on non-core types (#28207)
```

```html
<li>Update <code>Microsoft.PowerShell.Native</code> package version (#28171)</li>
<li>Update <code>Microsoft.PowerShell.PSResourceGet</code> to version 1.3.0-rc2 (#28363)</li>
```

---
# GL-013
  - Title: Do not retain changelog blocks that release automation removes
  - Category: Code Organization
  - Area: Markdown
  - Risk: Medium
  - State: Enabled

#### Keywords

['generated changelog', 'release automation', 'boilerplate removal', 'contributor block', 'generated content', 'manual edits']

#### Issue Description

Release changelogs contain sections managed by automation. Manually adding or retaining boilerplate that the automation removes creates noisy diffs and malformed generated output.

#### Detection Instructions

- **It is a violation** when a manually prepared changelog includes an empty or obsolete contributor block such as `<p>We thank the following contributors!</p>` when release automation is expected to remove that block.
- **It is a violation** when an empty `<summary>` or surrounding block exists only to host automation-managed content that has no entries.
- It is not a violation when the generated changelog contains actual contributor names and the documented release process requires the block.

#### Correction Instructions

Remove the obsolete block from the manual change and let release automation generate, populate, or remove contributor content. Review the rendered `<details>` structure after removal.

#### Additional Information

Do not manually compensate for a later automation stage unless the release process explicitly requires placeholder markup.

#### Examples

#### Violation
```html
<summary>

<p>Update to .NET SDK 8.0.426</p>

<p>We thank the following contributors!</p>
</summary>
```

#### Correct
```html
<summary>
<p>Update to .NET SDK 8.0.426</p>
</summary>
```

```markdown
<!-- Contributor content is omitted and left to release automation. -->
```

---
# GL-014
  - Title: Keep changelog detail summaries structurally valid and version-accurate
  - Category: Documentation
  - Area: Markdown
  - Risk: Medium
  - State: Enabled

#### Keywords

['details summary', 'sdk version', 'html structure', 'release changelog', 'summary placement', 'version accuracy']

#### Issue Description

Build-update sections use HTML `<details>` and `<summary>` elements. The summary must contain the exact SDK update text and close before the expanded body begins.

#### Detection Instructions

- **It is a violation** when the `.NET SDK` version shown in the `<summary>` does not match the version used by that release.
- **It is a violation** when contributor paragraphs or `<ul>` content are placed inside `<summary>` instead of after `</summary>`.
- **It is a violation** when `<summary>` is empty while the SDK update text appears elsewhere in the details block.
- For the reviewed preview entry, the exact text is `Update to .NET SDK 11.0.100-rc.2.26504.105`; for reviewed servicing entries, use their corresponding exact versions such as `10.0.404` or `10.0.405`.

#### Correction Instructions

Place one exact SDK-update paragraph between `<summary>` and `</summary>`. Put contributor acknowledgments and itemized changes after the closing summary tag. Validate the rendered Markdown and the version against build configuration.

#### Additional Information

The summary is the text visible when the details block is collapsed, so it must independently identify the update.

#### Examples

#### Violation
```html
<details>
<summary>
<p>Update to .NET SDK 10.0.404</p>
<p>We thank the following contributors!</p>
</summary>
<ul><li>Update a package</li></ul>
</details>
```

#### Correct
```html
<details>
<summary>
<p>Update to .NET SDK 10.0.405</p>
</summary>

<p>We thank the following contributors!</p>
<ul>
<li>Update a package</li>
</ul>
</details>
```
