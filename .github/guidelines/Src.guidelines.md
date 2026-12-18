---
description: 'C# correctness: timeout-bounded named mutex waits, legacy-version range checks, comments explaining remote-to-local console special cases'
name: src-guidelines
applyTo:
  - "src/**"
---

# Src Guidelines

---
# GL-002
  - Title: Bound mutex waits with a timeout
  - Category: Concurrency
  - Area: C#
  - Risk: High
  - State: Enabled

#### Keywords

['mutex timeout', 'bounded waiting', 'deadlock prevention', 'waitone', 'lock release', 'fallback behavior']

#### Issue Description

Waiting indefinitely for a named mutex can permanently block startup or identifier creation if another process abandons, leaks, or holds the mutex for too long.

#### Detection Instructions

- **It is a violation** when code calls parameterless `Mutex.WaitOne()` in the unique-identifier file creation path.
- **It is a violation** when the protected operation executes without tracking whether mutex ownership was acquired, either because the timed wait returned `true` or because it threw `AbandonedMutexException`.
- **It is a violation** when `ReleaseMutex()` is not placed in a `finally` block after ownership was acquired.
- It is not a violation when an intentionally indefinite wait is explicitly required by the API contract and cannot block a critical process path.

#### Correction Instructions

Call a timed overload such as `mutex.WaitOne(millisecondsTimeout: 200)` and track ownership. `WaitOne` transfers ownership before throwing `AbandonedMutexException`, so treat that exception as acquired and release the mutex in `finally`. Do not release it after a timeout, and follow the established fallback behavior.

#### Additional Information

A timeout means the mutex was not acquired and must not be released. An `AbandonedMutexException` means ownership was transferred to the waiting thread; record that ownership so `finally` releases it.

#### Examples

#### Violation
```csharp
using var mutex = new Mutex(false, "CreateUniqueUserId");
mutex.WaitOne();
return CreateUniqueIdentifierAndFile(s_uuidPath);
```

#### Correct
```csharp
using var mutex = new Mutex(initiallyOwned: false, name: "CreateUniqueUserId");
bool mutexAcquired = false;
try
{
    try
    {
        mutexAcquired = mutex.WaitOne(millisecondsTimeout: 200);
    }
    catch (AbandonedMutexException)
    {
        mutexAcquired = true;
    }

    if (mutexAcquired)
    {
        return CreateUniqueIdentifierAndFile(s_uuidPath);
    }
}
finally
{
    if (mutexAcquired)
    {
        mutex.ReleaseMutex();
    }
}

// Continue with the established fallback behavior.
return Guid.Empty;
```

---
# GL-003
  - Title: Use version ranges when all legacy versions require the same handling
  - Category: Code Correctness
  - Area: C#
  - Risk: Medium
  - State: Enabled

#### Keywords

['version boundary', 'legacy versions', 'sha-1 warning', 'catalog version', 'range check', 'compatibility']

#### Issue Description

A compatibility or security warning intended for every catalog version older than version 2 can be skipped if the condition checks only equality with version 1.

#### Detection Instructions

- **It is a violation** when `WarnIfLegacyCatalogVersion` uses `catalogVersion == 1` but the legacy SHA-1 behavior applies to every catalog version below 2.
- Verify the supported catalog-version contract before reporting the violation.
- It is not a violation if version 1 is the only possible legacy value and other values below 2 are explicitly rejected before this method is called.

#### Correction Instructions

When all pre-version-2 catalogs are legacy, replace the equality test with `catalogVersion < 2`. Add boundary tests covering values immediately below and at the threshold.

#### Additional Information

Version checks should express the semantic boundary rather than enumerate a single currently known value. This remains correct when older or sentinel versions are encountered.

#### Examples

#### Violation
```csharp
if (catalogVersion == 1)
{
    WriteLegacyHashWarning(catalogFilePath);
}
```

#### Correct
```csharp
if (catalogVersion < 2)
{
    WriteLegacyHashWarning(catalogFilePath);
}
```

```csharp
AssertWarning(catalogVersion: 1);
AssertNoWarning(catalogVersion: 2);
```

---
# GL-010
  - Title: Explain the remote-to-local behavior implemented by special-case branches
  - Category: Documentation
  - Area: C#
  - Risk: Low
  - State: Enabled

#### Keywords

['behavioral comment', 'remote session', 'clear-host', 'console buffer', 'special case', 'implementation rationale']

#### Issue Description

Comments on special-case console handling must explain why a remote whole-buffer request causes a local console operation. Merely describing the emitted sequence leaves the cross-session behavior unclear.

#### Detection Instructions

- **It is a violation** when the `SetBufferContents(Rectangle, BufferCell)` branch for rectangle `{-1, -1, -1, -1}` and fill character `' '` has a comment that does not explain that it clears the local console in response to `Clear-Host` on a remote Windows session.
- It is not a violation when the XML documentation or adjacent comment already states both the trigger and the local effect without redundant wording.

#### Correction Instructions

Replace implementation-only commentary with a concise explanation of the trigger, action, and remote Windows context.

#### Additional Information

Comments are most useful when they record intent and protocol semantics that cannot be inferred directly from the condition.

#### Examples

#### Violation
```csharp
// Emits the same sequence as the clear command.
WriteClearSequence();
```

#### Correct
```csharp
// Clears the local console in response to the whole-buffer clear
// requested by Clear-Host on the remote Windows session.
WriteClearSequence();
```
