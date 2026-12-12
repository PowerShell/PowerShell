---
description: 'Assets: package manifest localization declarations, target-release resource availability, avoiding unsupported languages'
name: assets-guidelines
applyTo:
  - "assets/**"
---

# Assets Guidelines

---
# GL-006
  - Title: Declare only localization resources shipped by the target release
  - Category: Build and Compilation
  - Area: XML
  - Risk: High
  - State: Enabled

#### Keywords

['resource availability', 'package manifest', 'target release', 'localization assets', 'resource declarations', 'version compatibility']

#### Issue Description

A package manifest must not advertise languages whose localization resources are unavailable in the targeted product version. Doing so can produce incomplete or invalid packages.

#### Detection Instructions

- **It is a violation** when a release-specific manifest contains `<Resource Language="..."/>` entries for which that release does not ship localization resources.
- For the reviewed 7.5 package, the newly added language entries such as `cs`, `de`, `es`, `fr`, `ja`, and `zh-Hans` are violations because their resources are unavailable.
- It is not a violation when the corresponding localized assets are present and included in that release's package.

#### Correction Instructions

Remove unsupported `<Resource>` elements from the target release's manifest. Confirm resource availability from the actual packaging inputs rather than copying the language list from a newer release.

#### Additional Information

Resource declarations are release-specific. A language supported on the main branch or a newer release may not exist on an older servicing branch.

#### Examples

#### Violation
```xml
<Resources>
  <Resource Language="en-US"/>
  <Resource Language="de"/>
  <Resource Language="ja"/>
</Resources>
```

#### Correct for a release with only English resources
```xml
<Resources>
  <Resource Language="en-US"/>
</Resources>
```
