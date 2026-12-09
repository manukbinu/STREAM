# 0008. Central package management and version pinning

Status: Accepted (2026-12-09). Built in Stage 1.

## Context

.NET 11 packages are already on NuGet, so "latest" would silently pull 11.x into a .NET 10 solution. Angular 22 requires TypeScript 6 and Node 22 or newer.

## Decision

- Every NuGet version is declared once, in `CompanyERP/Directory.Packages.props` (central package management with transitive pinning). Projects name packages without versions.
- Microsoft packages stay on the **10.0.x** line. A test fails if one moves past it; bumping needs a new ADR.
- `global.json` pins the SDK feature band. `dotnet-ef` is a local tool pinned to 10.0.16. `packages.lock.json` files are committed and CI restores in locked mode. `package-lock.json` does the same for npm.
- Analyzers run on every project as a `GlobalPackageReference`: banned APIs (`DateTime.UtcNow` and friends; time comes from `TimeProvider`) and the recommended .NET analysis level, with warnings as errors.
  NuGet vulnerability advisories warn without failing the build.
- Tests use xunit v3 on the Microsoft Testing Platform (`global.json` opts `dotnet test` in). Integration tests use real local PostgreSQL databases rather than containers, since Docker is not allowed.

## Consequences

Upgrading is a deliberate, reviewed change. A package added without a central version fails the build, and an unclassified project fails the architecture test.
