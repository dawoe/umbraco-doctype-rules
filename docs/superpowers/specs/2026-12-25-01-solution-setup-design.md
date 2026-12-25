# Spec 1: Solution setup, CI, versioning and release

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: nothing. Status: ready to plan.

## Intent

Give every later piece a place to land: a solution that builds, tests, packs and releases an (almost empty)
`Umbraco.Community.DocTypeRules` package for Umbraco 17, with the conventions of
`C:\forks\umbraco-page-not-found-tracker` (the reference), except for branching and versioning.

## Done when

- `dotnet build`, `dotnet test` and `dotnet pack` succeed from `src/` on a clean clone, and the client builds and
  tests with npm.
- The Umbraco 17 test site runs with the package installed and shows that the package's client bundle loaded (the
  package appears under Settings > Extension Insights; no visible UI is required).
- A pull request to `main` runs the validation workflow; a push to `main` produces a prerelease package; the release
  workflow, run by hand, publishes a stable package, tags the commit and creates a GitHub release with notes.
- README, CONTRIBUTING.md and CLAUDE.md describe the layout, the commands and the branching model.

## Solution

Follow the reference layout and file conventions (slnx, `Directory.Build.props`, central package management with
lock files, `.editorconfig`, `stylecop.json`, `InternalsVisibleTo` for the test projects, logo and package readme
under `src/assets`).

- `src/Umbraco.Community.DocTypeRules.slnx`
- `src/code/Umbraco.Community.DocTypeRules/`: entry package, the only packable project of the main package. Bundles
  the other assemblies and the client output, as the reference does.
- `src/code/Umbraco.Community.DocTypeRules.Core/`: models and interfaces.
- `src/code/Umbraco.Community.DocTypeRules.Infrastructure/`: composer, services, `DbContext`.
- `src/code/Umbraco.Community.DocTypeRules.Persistence.Sqlite/` and `.Persistence.SqlServer/`: EF Core providers with
  their own migrations and design-time factories.
- `src/code/Umbraco.Community.DocTypeRules.BackOffice/`: Razor class library with the Management API;
  `wwwroot/App_Plugins/DocTypeRules` is the client build output (gitignored).
- `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/`: TypeScript, Lit, Vite, Vitest.
- `src/test/`: `.Infrastructure.Tests`, `.BackOffice.Tests` (NUnit, Moq), `.Integration.Tests` (Umbraco integration
  tests on SQLite, database tests also on SQL Server), `.E2E` (Playwright).
- `test-sites/Website-V17/`: Umbraco 17 test site, in the solution, never packed, with unattended install and test-only
  credentials.
- `scripts/`: `add-migration.ps1`, `check-pending-model-changes.ps1`.

Target: `net10.0`, Umbraco `[17.0.0,18.0.0)`. This spec creates the projects with a composer and an empty client
bundle (one manifest file with no extensions that do anything). The table, API and UI come in spec 2. The persistence
projects exist but hold no migrations yet. The uSync, Deploy and MCP projects are created by their own specs.

## Branching (trunk-based)

- `main` is the only long-lived branch and targets the newest supported Umbraco major.
- Work happens on short-lived branches named `feature/<issue>-<slug>` or `fix/<issue>-<slug>` and merges to `main` by
  pull request (squash).
- When a new Umbraco major is supported, the previous line is branched once as `release/v17`, `release/v18`. Fixes for
  an older line branch off its release branch; fixes that apply to several lines are cherry-picked.

## Versioning

Nerdbank.GitVersioning. `version.json` in the repository root sets `17.0`; the patch number is the git height. The
package major equals the Umbraco major. Only the release workflow builds a public release (`-p:PublicRelease=true`) and
gets the stable version `17.0.<height>`; every other build gets the prerelease version `17.0.<height>-g<commit>`.
Packages built on a push to `main` or `release/v*` are published as those prereleases; pull request builds are never
published.

## Workflows

All three build the client (install, test, build), restore, build, check pending model changes, test (with a SQL
Server service container, test-only password), pack and check the package content, as in the reference. Each also has an E2E job that starts the test site on the
runner and runs the Playwright tests; nothing is published unless both jobs pass.

- `pr-validation.yml`: on pull requests to `main` and `release/v*`.
- `ci.yml`: on push to `main` and `release/v*`. Publishes the prerelease package to the MyGet feed `dawoe-umbraco`.
- `release.yml`: `workflow_dispatch`, allowed on `main` and `release/v*` only. Publishes the stable package to NuGet
  with OIDC login (as the reference), then creates the tag `v<version>` on the built commit and a GitHub release for
  that tag with generated release notes and the packages attached. The tag and release are created only after the
  NuGet push succeeded.

## Tests for this spec

- A unit test and an integration test that prove the harness works (the composer registers; Umbraco boots with the
  package).
- A Vitest test for the client project.
- One Playwright test: log in to the test site and find the package in the extension list.
- The package content check script, with its own tests, as in the reference.

## Decisions made here (my calls)

- Prerelease packages from `main` go to the MyGet feed `dawoe-umbraco` (decided by Dave); only releases go to NuGet.
- Tag format `v17.0.3`.
- CONTRIBUTING.md is new (the reference has none) and covers setup, commands, branching, tests and the "update the
  docs in the same change" rule.

## Moved to spec 2

These need the `DbContext` that spec 2 adds, so they are created there: `scripts/add-migration.ps1`,
`scripts/check-pending-model-changes.ps1` and its workflow step, the SQL Server service container in the workflows,
and the `Infrastructure.Tests` project.

## Left to the builder

Package versions, lock files, the exact NBGV settings, the workflow step details, node and .NET SDK pinning.

## Inspiration

None of the listed community packages; the setup follows the author's own page-not-found-tracker repository.
