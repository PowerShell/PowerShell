---
description: 'Dockerfile dependencies: derive container packages from a current authoritative runtime image, avoid outdated dependency lists'
name: tools-guidelines
applyTo:
  - "tools/**"
---

# Tools Guidelines

---
# GL-007
  - Title: Derive container dependencies from a current authoritative runtime image
  - Category: Build and Compilation
  - Area: Dockerfile
  - Risk: High
  - State: Enabled

#### Keywords

['container dependencies', 'authoritative source', 'runtime image', 'azure linux', 'stale reference', 'minimal packages']

#### Issue Description

Copying dependencies from an outdated document can omit current runtime requirements or add packages that the target runtime no longer needs.

#### Detection Instructions

- **It is a violation** when an Azure Linux 4.0/.NET 11 container dependency list is justified by an outdated runtime or image link instead of the corresponding current `dotnet/dotnet-docker` runtime-deps Dockerfile.
- **It is a violation** when packages such as `krb5-libs` are added without either appearing in the authoritative target runtime image or having a repository-specific documented requirement.
- It is not a violation when an additional package is required by repository functionality and the reason is documented and tested.

#### Correction Instructions

Compare the package list with the current runtime-deps Dockerfile for the exact .NET version, distribution, architecture, and channel. Remove unneeded packages and document any intentional repository-specific additions.

#### Additional Information

Use an exact target such as the .NET 11 Azure Linux 4.0 amd64 runtime-deps image rather than a nearby distribution or older runtime version.

#### Examples

#### Violation
```dockerfile
# Copied from an older Azure Linux image
RUN tdnf install -y dotnet-runtime-deps krb5-libs
```

#### Correct
```dockerfile
# Package set verified against the .NET 11 Azure Linux 4.0 runtime-deps image.
RUN tdnf install -y \
    ca-certificates \
    glibc \
    libgcc \
    && tdnf clean all
```

```dockerfile
# Repository-specific dependency with documented justification.
RUN tdnf install -y krb5-libs  # Required and tested for Kerberos remoting.
```
