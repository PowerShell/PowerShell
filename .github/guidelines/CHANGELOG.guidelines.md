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
  - Title: Remove only obsolete manual contributor placeholders
  - Category: Code Organization
  - Area: Markdown
  - Risk: Medium
  - State: Enabled

#### Keywords

['generated changelog', 'release automation', 'boilerplate removal', 'contributor block', 'generated content', 'manual edits']

#### Issue Description

Manually prepared changelog input can contain empty contributor placeholders that release automation removes. Keeping obsolete placeholders in the input creates noisy diffs, but generated compressed changelog sections may intentionally contain contributor summaries.

#### Detection Instructions

- **It is a violation** when a manually prepared changelog includes an empty or obsolete contributor block such as `<p>We thank the following contributors!</p>` and the release process is expected to remove it.
- **It is a violation** when an empty `<summary>` or surrounding block exists only to host automation-managed content that has no entries.
- It is not a violation when `PrintChangeLog` generates a contributor summary inside a compressed section's `<summary>`; that output is intentional.
- It is not a violation when generated changelog content contains actual contributor names and the documented release process requires the block.

#### Correction Instructions

Remove only the obsolete placeholder from the manually prepared input and let release automation generate, populate, or remove contributor content. Preserve contributor summaries generated by `PrintChangeLog`. Review the rendered `<details>` structure after removing a placeholder.

#### Additional Information

Do not manually compensate for a later automation stage unless the release process explicitly requires placeholder markup. This rule does not prohibit generated contributor summaries.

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
  - Title: Keep .NET SDK update detail summaries structurally valid and version-accurate
  - Category: Documentation
  - Area: Markdown
  - Risk: Medium
  - State: Enabled

#### Keywords

['details summary', 'sdk version', 'html structure', 'release changelog', 'summary placement', 'version accuracy']

#### Issue Description

.NET SDK update details use HTML `<details>` and `<summary>` elements. Their summary must identify the exact SDK update and close before the expanded body begins. Other compressed changelog sections may intentionally use a generated contributor summary.

#### Detection Instructions

- **It is a violation** when the `.NET SDK` version shown in a `.NET SDK update` detail block's `<summary>` does not match the version used by that release.
- **It is a violation** when contributor paragraphs or `<ul>` content are placed inside the `<summary>` of a detail block specifically summarizing a `.NET SDK update`, instead of after `</summary>`.
- **It is a violation** when the `<summary>` of a `.NET SDK update` detail block is empty while the SDK update text appears elsewhere in that block.
- It is not a violation when a non-SDK compressed section generated by `PrintChangeLog` places its contributor summary inside `<summary>`.
- For the reviewed preview entry, the exact text is `Update to .NET SDK 11.0.100-rc.2.26504.105`; for reviewed servicing entries, use their corresponding exact versions such as `10.0.404` or `10.0.405`.

#### Correction Instructions

For a `.NET SDK update` detail block, place one exact SDK-update paragraph between `<summary>` and `</summary>`. Put contributor acknowledgments and itemized changes after the closing summary tag. Do not alter generated contributor summaries in other compressed sections. Validate the rendered Markdown and SDK version against build configuration.

#### Additional Information

The summary is the text visible when the details block is collapsed, so an SDK-update detail block must independently identify that update. This rule does not apply to other compressed changelog sections.

#### Examples

#### Violation in a .NET SDK update detail block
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
