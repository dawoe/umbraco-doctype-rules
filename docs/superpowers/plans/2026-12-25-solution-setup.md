# Solution Setup Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An almost empty `Umbraco.Community.DocTypeRules` solution for Umbraco 17 that builds, tests, packs and releases, with a test site that loads the package's client bundle.

**Architecture:** Layered projects copied in shape from the reference repository; one NuGet package (the entry project) carries every assembly and the client bundle. Versions come from git through Nerdbank.GitVersioning; three GitHub workflows validate pull requests, publish prereleases from `main`, and publish tagged stable releases on demand.

**Tech Stack:** .NET 10, Umbraco 17, NUnit + Moq + coverlet, StyleCop, Vite + Lit + TypeScript + Vitest (Node 24), Playwright with `@umbraco/playwright-testhelpers`, Nerdbank.GitVersioning, GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-12-25-01-solution-setup-design.md` (issue #2). Umbrella: `docs/superpowers/specs/2026-12-25-doctype-rules-overall-design.md`.

## How to use the reference

The reference is `C:\forks\umbraco-page-not-found-tracker`, branch `v17/develop` (its Umbraco 17 line). Read a file with:

```bash
MSYS_NO_PATHCONV=1 git -C /c/forks/umbraco-page-not-found-tracker show v17/develop:<path>
```

"Copy from the reference" means: take that file, replace `PageNotFoundTracker` with `DocTypeRules` and `page-not-found-tracker` with `doctype-rules`, and remove everything that belongs to the reference's features (tracking, blocking, redirects, samples, doc checks). Do not check out or modify the reference repository.

## Global Constraints

- Target framework `net10.0`; Umbraco package references `[17.0.0,18.0.0)`; `@umbraco-cms/backoffice` `~17.0.0`.
- NuGet id `Umbraco.Community.DocTypeRules`; the entry project is the only packable project.
- Client output folder and package name: `App_Plugins/DocTypeRules`, bundle file `entry-point.js`. Manifest aliases start with `DocTypeRules.`.
- Classes are `internal sealed` unless they must be public. Composers must be public (Umbraco discovers them).
- Follow `src/.editorconfig` and `src/stylecop.json` (copied from the reference). Nullable warnings are errors. No build warnings introduced.
- Central package management with `packages.lock.json` per project; commit the lock files.
- Branch for this work: `feature/2-solution-setup`, off `main`. Conventional Commits. Pull request title `Setup: Solution, CI, versioning and release (closes #2)` with `Fixes #2` in the body.
- Test-only credentials (the reference's `admin@example.com` values) may appear in launch settings and `.env.example`; no real secret is ever committed.
- Check the local Umbraco source (`C:\forks\Umbraco-CMS-release-17.4.2\Umbraco-CMS-release-17.4.2`) before decompiling or downloading anything.

## Deferred to spec 2 (deviations from spec 1, each needs the `DbContext` that spec 2 adds)

- `scripts/add-migration.ps1`, `scripts/check-pending-model-changes.ps1`, the `dotnet-ef` tool manifest and the "check pending model changes" workflow step.
- The SQL Server service container in the workflows.
- `Umbraco.Community.DocTypeRules.Infrastructure.Tests` (Infrastructure has nothing to test yet).

## Review Focus

1. **Pack without a client build** must fail with a message that says how to build the client, not produce a package without the bundle. Test in Task 3.
2. **A shallow clone in CI** gives Nerdbank.GitVersioning a wrong height. Every workflow checks out with `fetch-depth: 0`. Checked in Task 6.
3. **Release started on a branch other than `main` or `release/v*`** must stop before anything is published. Checked in Task 6.
4. **Release re-run after a partial failure** (package pushed, tag missing, or tag present) must finish without error and without a second tag. Checked in Task 6.
5. **A dev-machine URL in the shipped bundle** (`localhost`) must fail the package check. Test in Task 3.

---

### Task 1: Solution skeleton, code projects and the BackOffice composer

**Files:**
- Create: `.gitattributes`, `nuget.config`, `src/.editorconfig`, `src/stylecop.json` (copy from the reference); extend the existing `.gitignore` with the reference's entries
- Create: `src/Directory.Build.props`, `src/Directory.Packages.props`, `src/test/Directory.Build.props`
- Create: `src/Umbraco.Community.DocTypeRules.slnx`
- Create: `src/code/Umbraco.Community.DocTypeRules/Umbraco.Community.DocTypeRules.csproj` (plain for now; packaging comes in Task 3)
- Create: `src/code/Umbraco.Community.DocTypeRules.Core/…Core.csproj`, `….Infrastructure/…Infrastructure.csproj`, `….Persistence.Sqlite/…csproj`, `….Persistence.SqlServer/…csproj`, `….BackOffice/…BackOffice.csproj`
- Create: `src/code/Umbraco.Community.DocTypeRules.BackOffice/BackOfficeComposer.cs`
- Create: `src/code/Umbraco.Community.DocTypeRules.Core/DocTypeRulesConstants.cs`
- Test: `src/test/Umbraco.Community.DocTypeRules.BackOffice.Tests/…BackOffice.Tests.csproj`, `BackOfficeComposerTests.cs`

**Interfaces:**
- Produces: `internal static class DocTypeRulesConstants` with `public const string PackageName = "DocTypeRules";` and `public const string ApiName = "doctype-rules";`
- Produces: `public sealed class BackOfficeComposer : IComposer` that registers the package's OpenAPI document named `DocTypeRulesConstants.ApiName` with title `Doctype Rules Management API`, the way the reference's `BackOfficeComposer` does (keep only the document registration).

Decisions:
- `Directory.Build.props`: copy from the reference; `TargetFramework` `net10.0`; product, URLs and description for this repository (`https://github.com/dawoe/umbraco-doctype-rules`, description "Extra per-document-type rules for the Umbraco backoffice: restrictions, visibility and conditional properties."); remove `AssemblyVersion` and `VersionPrefix`; keep `PackageIcon`, the logo item and the readme item (`src/assets/logo.png` and `logo.svg` already exist on this branch).
- `Directory.Packages.props`: Umbraco packages at `[17.0.0,18.0.0)`; test packages as in the reference; no `Microsoft.EntityFrameworkCore.Design` and no `Umbraco.Cms.Persistence.EFCore` yet.
- Project references: Infrastructure → Core; BackOffice → Core; both Persistence projects → Infrastructure; entry → Infrastructure, BackOffice, both Persistence projects. All but the entry project have `IsPackable=false`. The Persistence projects contain no code yet.
- The slnx lists the code projects and `BackOffice.Tests`. Later tasks add their projects.

- [ ] **Step 1: Create branch `feature/2-solution-setup` from `main`.**

- [ ] **Step 2: Create the build files, the slnx and the six code projects (no composer yet). Run `dotnet build src/` and expect 0 errors, 0 warnings.**

- [ ] **Step 3: Write the failing test** in `BackOfficeComposerTests.cs`:

```csharp
[Test]
public void Compose_RegistersThePackageOpenApiDocument()
{
    // Arrange: an IUmbracoBuilder mock whose Services is a real ServiceCollection.
    // Act: new BackOfficeComposer().Compose(builder); build the provider.
    // Assert:
    SwaggerGenOptions options = provider.GetRequiredService<IOptions<SwaggerGenOptions>>().Value;
    Assert.That(options.SwaggerGeneratorOptions.SwaggerDocs.ContainsKey("doctype-rules"), Is.True);
    Assert.That(options.SwaggerGeneratorOptions.SwaggerDocs["doctype-rules"].Title, Is.EqualTo("Doctype Rules Management API"));
}
```

- [ ] **Step 4: Run `dotnet test src/test/Umbraco.Community.DocTypeRules.BackOffice.Tests` and expect a compile failure (`BackOfficeComposer` does not exist).**

- [ ] **Step 5: Implement `DocTypeRulesConstants` and `BackOfficeComposer`.**

- [ ] **Step 6: Run the test again and expect PASS. Run `dotnet build src/` and expect 0 warnings.**

- [ ] **Step 7: Commit** (`chore(setup): add solution skeleton and backoffice composer`), including `packages.lock.json` files.

---

### Task 2: BackOffice client project

**Files:**
- Create in `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/`: `package.json`, `package-lock.json`, `tsconfig.json`, `vite.config.ts`, `.gitignore`, `public/umbraco-package.json`, `src/entry.ts`, `src/manifests.ts`
- Test: `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/src/entry.test.ts`
- Modify: `.gitignore` (ignore `src/code/Umbraco.Community.DocTypeRules.BackOffice/wwwroot/App_Plugins/`)

**Interfaces:**
- Produces: `export const manifests: Array<UmbExtensionManifest> = [];` in `src/manifests.ts`. Later specs add their manifests here.
- Produces: `export const onInit: UmbEntryPointOnInit` in `src/entry.ts` that calls `extensionRegistry.registerMany(manifests)`.
- Produces: build output `src/code/Umbraco.Community.DocTypeRules.BackOffice/wwwroot/App_Plugins/DocTypeRules/entry-point.js` and `umbraco-package.json`.

Decisions:
- Copy `package.json`, `tsconfig.json` and `vite.config.ts` from the reference. Drop the `generate-client` and `check-samples` scripts and `@hey-api/openapi-ts` (spec 2 adds the API client). `@umbraco-cms/backoffice` at `~17.0.0`.
- `public/umbraco-package.json`: name `DocTypeRules`, version `17.0.0`, one `backofficeEntryPoint` with alias `DocTypeRules.EntryPoint`, name `DocTypeRules Entry Point`, js `/App_Plugins/DocTypeRules/entry-point.js`.

- [ ] **Step 1: Create the project files without `entry.ts` and `manifests.ts`; run `npm install`.**

- [ ] **Step 2: Write the failing tests** in `src/entry.test.ts`:

```ts
it('registers every package manifest on init', () => {
  const registerMany = vi.fn();
  onInit({} as never, { registerMany } as never);
  expect(registerMany).toHaveBeenCalledWith(manifests);
});

it('gives every manifest an alias that starts with DocTypeRules.', () => {
  expect(manifests.every((m) => m.alias.startsWith('DocTypeRules.'))).toBe(true);
});
```

- [ ] **Step 3: Run `npm test` and expect FAIL (modules not found).**

- [ ] **Step 4: Implement `src/manifests.ts` and `src/entry.ts`.**

- [ ] **Step 5: Run `npm test` (expect PASS) and `npm run build` (expect `entry-point.js` and `umbraco-package.json` in the BackOffice `wwwroot/App_Plugins/DocTypeRules`).**

- [ ] **Step 6: Commit** (`chore(client): add backoffice client project`).

---

### Task 3: Single NuGet package, git versioning and the package check

**Files:**
- Modify: `src/code/Umbraco.Community.DocTypeRules/Umbraco.Community.DocTypeRules.csproj`, `…BackOffice/…BackOffice.csproj`
- Modify: `src/Directory.Build.props`, `src/Directory.Packages.props`
- Create: `version.json` (repository root), `src/assets/readme.md`
- Create: `.github/scripts/check-package.ps1`
- Test: `.github/scripts/tests/check-package.tests.ps1`

**Interfaces:**
- Produces: `dotnet pack src/ -c Release --output <dir>` writes exactly one `Umbraco.Community.DocTypeRules.<version>.nupkg` (plus its `.snupkg`).
- Produces: version rule. A normal build gives `17.0.<height>-g<commit>` (a prerelease). A build with `-p:PublicRelease=true` gives `17.0.<height>`.
- Produces: `check-package.ps1 -PackageDirectory <dir>` exits 0 for a complete package and throws otherwise.

Decisions:
- Entry and BackOffice csproj: copy the packaging set-up from the reference (Razor SDK, `BundleReferencedProjectAssemblies`, static web assets linked from the BackOffice `wwwroot`, `EnsureClientBundleBuiltBeforePack` with the DocTypeRules paths in its message). The entry project references `Umbraco.Cms.Api.Management` only.
- `version.json`:

```json
{
  "$schema": "https://raw.githubusercontent.com/dotnet/Nerdbank.GitVersioning/main/src/NerdBank.GitVersioning/version.schema.json",
  "version": "17.0"
}
```

  No `publicReleaseRefSpec`: only the release workflow makes a public release, by passing `-p:PublicRelease=true`.
- `Nerdbank.GitVersioning` is added to `Directory.Packages.props` and referenced in `src/Directory.Build.props` with `PrivateAssets="all"`.
- `check-package.ps1`: copy from the reference. Expected entries: the six assemblies under `lib/net10.0/` (`Umbraco.Community.DocTypeRules.dll`, `.Core.dll`, `.Infrastructure.dll`, `.BackOffice.dll`, `.Persistence.Sqlite.dll`, `.Persistence.SqlServer.dll`), `staticwebassets/App_Plugins/DocTypeRules/entry-point.js` `staticwebassets/App_Plugins/DocTypeRules/umbraco-package.json`, `logo.png` and `readme.md`. Keep the `localhost` check.
- `check-package.tests.ps1`: plain PowerShell in the style of the reference's `.github/scripts/tests/check-doc-links.tests.ps1`. It builds small zip files named `*.nupkg` in a temp folder.

- [ ] **Step 1: Write the failing script tests.** Cases and expected results:
  - a package with all ten entries: passes
  - a package without `lib/net10.0/Umbraco.Community.DocTypeRules.Core.dll`: throws, message contains `is missing`
  - a package whose `entry-point.js` contains `https://localhost:44401`: throws, message contains `localhost`
  - a folder with two `.nupkg` files: throws, message contains `Expected exactly one`
  - a folder with one `.nupkg` and one `.symbols.nupkg`: passes

- [ ] **Step 2: Run `pwsh .github/scripts/tests/check-package.tests.ps1` and expect FAIL (script missing).**

- [ ] **Step 3: Add `check-package.ps1`; run the tests and expect PASS.**

- [ ] **Step 4: Add `version.json`, the Nerdbank.GitVersioning reference and the packaging set-up. Add `src/assets/readme.md` (short NuGet readme: what the package does, link to the repository).**

- [ ] **Step 5: Verify the missing-bundle guard.** Delete the BackOffice `wwwroot/App_Plugins` folder, run `dotnet pack src/ -c Release --output ./artifacts/nuget` and expect an error containing `the backoffice client bundle is missing`.

- [ ] **Step 6: Verify the package and its versions.** Run `npm run build` in the client project, then:

```bash
dotnet pack src/ -c Release --output ./artifacts/pre
pwsh .github/scripts/check-package.ps1 -PackageDirectory ./artifacts/pre
dotnet pack src/ -c Release -p:PublicRelease=true --output ./artifacts/stable
pwsh .github/scripts/check-package.ps1 -PackageDirectory ./artifacts/stable
```

Expected: both checks pass; the first file name matches `Umbraco.Community.DocTypeRules.17.0.<n>-g<hash>.nupkg`, the second `Umbraco.Community.DocTypeRules.17.0.<n>.nupkg`. Add `artifacts/` to `.gitignore`.

- [ ] **Step 7: Commit** (`chore(setup): pack a single package with git-based versions`).

---

### Task 4: Test site and integration tests

**Files:**
- Create in `test-sites/Website-V17/`: `Website-V17.csproj`, `Program.cs`, `appsettings.json`, `appsettings.Development.json`, `Properties/launchSettings.json`, `.gitignore`
- Create in `src/test/Umbraco.Community.DocTypeRules.Integration.Tests/`: the csproj, `appsettings.Tests.json`, `PackageBootTests.cs`
- Modify: `src/Umbraco.Community.DocTypeRules.slnx`

**Interfaces:**
- Produces: the test site at `https://localhost:44401` (launch profile `single-site`), SQLite, unattended install with the reference's test-only user. Task 5 relies on the URL and the user.

Decisions:
- Copy the site files from the reference. One launch profile only (`single-site`). No starter kit, no MCP settings, no `TestSetup` folder. `Umbraco.Cms` and `Umbraco.Cms.DevelopmentMode.Backoffice` pinned to the newest 17.x on NuGet. `Program.cs` is the standard Umbraco 17 one (no package call is needed).
- The site project-references the entry project, BackOffice and both Persistence projects, for the reason given in the reference's csproj comment. It is in the slnx and has `IsPackable=false`. The database file and `umbraco/Data` are gitignored.
- Integration test project: copy the csproj and `appsettings.Tests.json` from the reference (keep the NUnit 3.14 override and the deps.json copy target; drop the package's own settings section).

- [ ] **Step 1: Write the failing test** in `PackageBootTests.cs`, an `UmbracoIntegrationTest` that composes the package's composers the same way the reference's integration tests do:

```csharp
[Test]
public void Umbraco_Boots_WithThePackageOpenApiDocumentRegistered()
{
    SwaggerGenOptions options = GetRequiredService<IOptions<SwaggerGenOptions>>().Value;
    Assert.That(options.SwaggerGeneratorOptions.SwaggerDocs.ContainsKey("doctype-rules"), Is.True);
}
```

- [ ] **Step 2: Run `dotnet test src/test/Umbraco.Community.DocTypeRules.Integration.Tests` and expect FAIL (project or composition missing).**

- [ ] **Step 3: Create the integration test project and make the test pass.**

- [ ] **Step 4: Create the test site and add both projects to the slnx. Run `dotnet build src/` and expect 0 errors.**

- [ ] **Step 5: Verify the site by hand.** Build the client, run `dotnet run --project test-sites/Website-V17 --launch-profile single-site`, and check that `https://localhost:44401/App_Plugins/DocTypeRules/entry-point.js` returns 200 and that Settings > Extension Insights lists `DocTypeRules Entry Point`. Stop the site.

- [ ] **Step 6: Commit** (`chore(setup): add Umbraco 17 test site and integration tests`).

---

### Task 5: Playwright E2E project

**Files:**
- Create in `src/test/Umbraco.Community.DocTypeRules.E2E/`: `package.json`, `package-lock.json`, `tsconfig.json`, `playwright.config.ts`, `.env.example`, `.gitignore`, `tests/auth.setup.ts`
- Test: `src/test/Umbraco.Community.DocTypeRules.E2E/tests/package.spec.ts`

**Interfaces:**
- Consumes: the test site from Task 4 at `https://localhost:44401` with the test-only user.

Decisions: copy every file except the feature specs from the reference. The tests run against a running test site, locally and in the workflows (Task 6). `playwright.config.ts` keeps `ignoreHTTPSErrors: true`, so the runner's untrusted development certificate is not a problem.

- [ ] **Step 1: Create the project files and run `npm install` and `npx playwright install chromium`.**

- [ ] **Step 2: Write the test** in `tests/package.spec.ts`:
  - `serves the client bundle`: a request to `/App_Plugins/DocTypeRules/entry-point.js` returns status 200.
  - `loads the package in the backoffice`: after opening the backoffice, Settings > Extension Insights shows a row with the text `DocTypeRules Entry Point`.

- [ ] **Step 3: With the site stopped, run `npm run test:e2e` and expect FAIL (connection refused). Start the site, run again and expect 2 passed.**

- [ ] **Step 4: Commit** (`test(e2e): add Playwright project with a package smoke test`).

---

### Task 6: GitHub workflows

**Files:**
- Create: `.github/workflows/pr-validation.yml`, `.github/workflows/ci.yml`, `.github/workflows/release.yml`

Decisions:
- Shared build job in all three (copy the step list from the reference's `pr-validation.yml` on `v17/develop`): checkout with `fetch-depth: 0`, Node `24.x`, .NET `10.x`, client `npm ci` / `npm test` / `npm run build`, `pwsh .github/scripts/tests/check-package.tests.ps1`, `dotnet restore --locked-mode`, build, test with coverage, pack, `check-package.ps1`, upload the `nuget` artifact. No SQL Server service, no pending-model-changes step, no doc checks.
- `e2e` job, in all three workflows, next to the build job (the reference has no such job; this is new):
  - checkout, Node `24.x`, .NET `10.x`, client `npm ci` and `npm run build`;
  - `dotnet dev-certs https`, then `dotnet build test-sites/Website-V17 -c Release`;
  - start the site in the background with `dotnet run --project test-sites/Website-V17 -c Release --no-build --launch-profile single-site`, writing its output to `site.log`;
  - wait until `https://localhost:44401/umbraco/management/api/v1/server/status` answers with `"serverStatus":"Run"` (poll every 5 seconds, give up after 3 minutes and print `site.log`);
  - in the E2E project: `npm ci`, `npx playwright install --with-deps chromium`, copy `.env.example` to `.env`, `npm run test:e2e`;
  - on failure upload `site.log` and Playwright's `test-results` folder as an artifact.
- `pr-validation.yml`: `on: pull_request` for branches `main` and `release/v*`. Build and `e2e` jobs. `permissions: contents: read`.
- `ci.yml`: `on: push` for branches `main` and `release/v*`. Build and `e2e` jobs, then a `deploy` job (`needs: [build, e2e]`) that pushes the prerelease package to the MyGet feed `dawoe-umbraco` with the API key (`secrets.MYGET_API_KEY`) and `--skip-duplicate`. Only `release.yml` pushes to NuGet.
- `release.yml`: `on: workflow_dispatch`.
  - First step of the build job fails with `Releases run from main or release/v* only.` unless `github.ref` is `refs/heads/main` or starts with `refs/heads/release/v`.
  - Pack with `-p:PublicRelease=true`.
  - `deploy` job (`needs: [build, e2e]`, `permissions: contents: write, id-token: write`): push to NuGet with `--skip-duplicate`; read the version from the `.nupkg` file name; fail if it contains `-`; create and push the tag `v<version>` on `github.sha` unless the tag already exists; run `gh release create v<version> --generate-notes --verify-tag` with the `.nupkg` and `.snupkg` attached unless the release already exists.
  - Order: NuGet push, then tag, then release.

- [ ] **Step 1: Write the three workflow files.**

- [ ] **Step 2: Lint them.** Run `actionlint` if available (`go run github.com/rhysd/actionlint/cmd/actionlint@latest` or the downloaded binary); otherwise parse each file with `pwsh -c "ConvertFrom-Yaml"` or `python -c "import yaml,sys; yaml.safe_load(open(sys.argv[1]))"`. Expected: no errors.

- [ ] **Step 3: Check the Review Focus items by reading the files:** every `actions/checkout` has `fetch-depth: 0`; the release guard is the first step and runs before any publish step; tag and release creation are each skipped when they already exist; nothing in `pr-validation.yml` publishes; every `deploy` job needs both `build` and `e2e`.

- [ ] **Step 4: Commit** (`ci: add PR validation, prerelease and release workflows`).

The workflows can only be proven on GitHub. `pr-validation.yml` runs on this branch's pull request (Task 7). `ci.yml` needs the MyGet API key and `release.yml` the NuGet trusted-publishing set-up, both listed under "Needs Dave"; they are first exercised after the merge.

---

### Task 7: Documentation, final verification and pull request

**Files:**
- Modify: `README.md`
- Create: `CONTRIBUTING.md`, `CLAUDE.md`, `umbraco-marketplace.json` (copy and adapt from the reference)

Content decisions:
- `README.md`: what the package will do (the rule list from the overall design, marked as planned), requirements (Umbraco 17, .NET 10), status "in development", a "Credits" section naming the packages that inspired it (Cogworks.ContentGuard / ContentLock, Content Protector, Our.Umbraco.NodeDefender, DotSee.Discipline, Clip.Umbraco, Umbraco.Community.AdminOnly, Our.Umbraco.ConditionalDisplayers), links to `CONTRIBUTING.md` and the specs.
- `CONTRIBUTING.md`: prerequisites, the commands used in this plan (client build and test, `dotnet build/test/pack`, running the test site, E2E), trunk-based branching with `feature/<issue>-<slug>` and `fix/<issue>-<slug>`, `release/v*` lines, how versions and releases work, the coding rules from the overall design, and "update the docs in the same change".
- `CLAUDE.md`: project overview, solution layout, commands, the spec and plan index, the branching and release model, the rule to check the local Umbraco sources first, and the list of items deferred to spec 2.

- [ ] **Step 1: Write the three documents and the marketplace file.**

- [ ] **Step 2: Fresh full verification.** From a clean tree (`git clean -xfd -e node_modules` is fine): client `npm ci`, `npm test`, `npm run build`; `dotnet build src/ -c Release` (0 warnings); `dotnet test src/ -c Release` (all pass); `dotnet pack src/ -c Release --output ./artifacts/nuget`; `check-package.ps1` (passes); start the test site and run the E2E tests (2 passed).

- [ ] **Step 3: Commit** (`docs: add README, CONTRIBUTING and CLAUDE.md`), push the branch and open the pull request named in Global Constraints. Confirm the `PR validation` workflow passes on it.

---

## Needs Dave (cannot be done from the repository)

- The NuGet user is set up. Check that the trusted-publishing policy on nuget.org names the workflow file `release.yml`, and that the repository secret `NUGET_USER` exists; a policy for a different file name makes the `deploy` job fail at login.
- The repository secret `MYGET_API_KEY` for the MyGet feed `dawoe-umbraco`, which `ci.yml` pushes prereleases to.
