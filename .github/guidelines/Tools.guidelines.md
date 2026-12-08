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

- **It is a violation** when an Azure Linux 4.0/.NET 11 container dependency list is justified by an outdated runtime or image link instead of the corresponding `dotnet/dotnet-docker` runtime-deps Dockerfile for the target version, distribution, and architecture.
- **It is a violation** when the package list omits dependencies present in that exact target image without a documented reason.
- **It is a violation** when packages such as `krb5-libs` are added without either appearing in the authoritative target runtime image or having a repository-specific documented requirement.
- It is not a violation when an additional package is required by repository functionality and the reason is documented and tested.

#### Correction Instructions

Compare the complete package list with the runtime-deps Dockerfile for the exact .NET version, distribution, architecture, and channel. Keep all required packages; document and test any intentional repository-specific additions.

#### Additional Information

Use the exact target image rather than a nearby distribution or older runtime version. For example, the .NET 11 Azure Linux 4.0 amd64 snapshot uses `ca-certificates`, `glibc`, `icu`, `libgcc`, `libstdc++`, `openssl-libs`, and `tzdata`; see the [pinned runtime-deps Dockerfile](https://github.com/dotnet/dotnet-docker/blob/b07059c572629b1529b7f8a6bbdfc7b8059c258b/src/runtime-deps/11.0/azurelinux4.0/amd64/Dockerfile#L8-L27).

#### Examples

#### Violation
```dockerfile
# Copied from an older Azure Linux image
RUN tdnf install -y dotnet-runtime-deps krb5-libs
```

#### Correct
```dockerfile
# Complete package set from the .NET 11 Azure Linux 4.0 amd64 runtime-deps image.
RUN dnf --refresh do -y \
    --action=install \
    ca-certificates \
    \
    # .NET dependencies
    glibc \
    icu \
    libgcc \
    libstdc++ \
    openssl-libs \
    tzdata \
    --action=upgrade \
    ca-certificates \
    && dnf clean all
```
