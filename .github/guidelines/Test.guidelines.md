---
description: 'PowerShell tests: fail on unmatched switch -Regex clauses, name tests with explicit behaviors and edge conditions'
name: test-guidelines
applyTo:
  - "test/**"
---

# Test Guidelines

---
# GL-004
  - Title: Make tests fail when the expected switch clause does not match
  - Category: Testing
  - Area: PS1
  - Risk: High
  - State: Enabled

#### Keywords

['false-positive tests', 'switch regex', 'assertion reachability', 'default clause', 'matches variable', 'negative path']

#### Issue Description

Assertions placed only inside a `switch -Regex` clause are never executed if matching regresses, allowing the test to pass without validating anything.

#### Detection Instructions

- **It is a violation** when a test's only assertions are inside an expected `switch -Regex` clause and the switch has no `default` failure or post-switch assertion proving that the clause ran.
- **It is a violation** when a test of `$Matches` can complete with zero assertions after the input fails to match.
- It is not a violation when the test captures the switch result and asserts after the switch that the expected clause matched.

#### Correction Instructions

Add `default { throw 'Expected the clause to match' }`, set and assert a match flag after the switch, or capture and assert the switch result. Ensure both the matching behavior and `$Matches` contents are verified.

#### Additional Information

Tests must validate assertion reachability. An assertion inside a conditional construct does not prove that the construct selected the expected branch.

#### Examples

#### Violation
```powershell
switch -Regex ('name=PowerShell') {
    '^name=(?<value>.+)$' {
        $Matches.value | Should -Be 'PowerShell'
    }
}
```

#### Correct
```powershell
switch -Regex ('name=PowerShell') {
    '^name=(?<value>.+)$' {
        $Matches.value | Should -Be 'PowerShell'
    }
    default {
        throw 'Expected the clause to match'
    }
}
```

#### Also correct
```powershell
$matched = $false
switch -Regex ('name=PowerShell') {
    '^name=(?<value>.+)$' {
        $matched = $true
        $Matches.value | Should -Be 'PowerShell'
    }
}
$matched | Should -BeTrue
```

---
# GL-009
  - Title: State the tested edge condition explicitly in test names
  - Category: Testing
  - Area: PS1
  - Risk: Low
  - State: Enabled

#### Keywords

['test naming', 'path variable', 'undefined environment', 'edge condition', 'behavior description', 'pester']

#### Issue Description

A test name should identify both the behavior and the edge condition being verified so failures can be understood without reading the implementation.

#### Detection Instructions

- **It is a violation** when a Pester `It` description for the PATH update scenario omits that `PATH` is not defined.
- The reviewed scenario must describe that `pwsh` updates `PATH` correctly even if `PATH` is not defined.
- It is not a violation when the condition is supplied by a clearly named enclosing `Context` and the complete test name remains unambiguous in test output.

#### Correction Instructions

Rename the test to include the actor, expected behavior, and undefined-PATH condition.

#### Additional Information

Descriptive names improve CI diagnostics and prevent an edge-case test from being mistaken for an ordinary PATH update test.

#### Examples

#### Violation
```powershell
It 'updates PATH correctly' {
    # PATH is intentionally absent.
}
```

#### Correct
```powershell
It 'pwsh updates PATH correctly even if PATH is not defined' {
    # Test body
}
```
