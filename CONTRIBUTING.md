# Contributing to Doctype Rules

## Prerequisites

- .NET SDK 10 (`global.json` pins it)
- Node.js 24
- PowerShell 7 (`pwsh`), for the package check
- A trusted ASP.NET Core development certificate (`dotnet dev-certs https --trust`), for the test site

## Layout

| Path | What it is |
|---|---|
| `src/code/Umbraco.Community.DocTypeRules` | The entry project. It is the only project that is packed; it bundles the others. |
| `src/code/*.Core`, `*.Infrastructure`, `*.Persistence.Sqlite`, `*.Persistence.SqlServer`, `*.BackOffice` | The layers of the package. |
| `src/code/*.BackOffice.Client` | The backoffice client (TypeScript, Lit, Vite). Builds into `*.BackOffice/wwwroot/App_Plugins/DocTypeRules`. |
| `src/test` | Unit tests, Umbraco integration tests and the Playwright E2E project. |
| `test-sites/Website-V17` | An Umbraco 17 site that references the package projects. |
| `docs/superpowers` | The specifications and implementation plans. |

## Build and test

Client (in `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client`):

```
npm ci
npm test
npm run build
```

Build the client before packing or starting the test site: the bundle is not committed.

Server (in `src`):

```
dotnet build
dotnet test
dotnet pack -c Release --output ../artifacts/nuget
pwsh ../.github/scripts/check-package.ps1 -PackageDirectory ../artifacts/nuget
```

The build must finish with 0 warnings; CI fails on any warning. The package check fails when the package misses an assembly, the client bundle, the icon or the readme.

Package versions are pinned by `packages.lock.json` files. When you add or update a package, run `dotnet restore --force-evaluate` in `src` and commit the changed lock files.

## Management API

The package has its own API under `/umbraco/doctyperules/api/v1`, for signed-in backoffice users. With the test site running, its OpenAPI document is at `https://localhost:44401/umbraco/swagger/doctype-rules/swagger.json`.

| Request | Needs access to | What it does |
|---|---|---|
| `GET /document-type/{key}` | Settings section | The rules of a document type, with warnings. |
| `PUT /document-type/{key}` | Settings section | Replaces them. |
| `GET /effective?key=...&key=...` | Content section | The rules that apply to content of the given document types, including those of compositions. At most 40 keys per request, because of the URL length a default IIS accepts. |

The client calls it through a generated TypeScript client in `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/src/api`, which is committed and never edited by hand. The generator (`@hey-api/openapi-ts`) stays in the range `@umbraco-cms/backoffice` peer-requires (`^0.85.0` for 17.0): with another version `npm ci` fails. Regenerate it after a change to the API: start the test site, then run (PowerShell, in the client folder)

```
$env:NODE_TLS_REJECT_UNAUTHORIZED = '0'
npm run generate-client
```

The variable turns off certificate checks for the self-signed development certificate. Set it in that shell only and close it afterwards. Set `OPENAPI_URL` to generate from another site. The requests (`src/rules/rules.requests.ts`) go through Umbraco's own HTTP client, `umbHttpClient`, which has the server URL, the authentication and the handling of an expired session.

## Saving rules in the backoffice

Rules have no save button. A workspace context on the document type workspace (`src/rules/rules-workspace.context.ts` in the client) holds the edited rules and sends them after Umbraco reports that it saved the document type. The logic is in three plain classes with unit tests; the context only connects them to Umbraco:

| Class | Does |
|---|---|
| `RulesDraft` | Holds the edited rules next to the stored ones, and moves property rules to the key the server kept. |
| `RulesSaveCoordinator` | Saves changed rules after a create or update, one save at a time. A failed save keeps the rules for the next one. When the document type is saved in another open workspace, it reloads the rules, or keeps edited ones and warns. |
| `UnsavedRulesGuard` | Asks before leaving when only rules changed. When Umbraco has changes too, Umbraco asks. |

### Adding a rule control

The Rules tab of a document type and the Rules tab of the property settings show whatever is registered for them; each shows a text when nothing is. The types are in `src/rules/extension-types.ts`:

```ts
{
  type: 'docTypeRulesDocumentEditor', // or 'docTypeRulesPropertyEditor'
  alias: 'DocTypeRules.DocumentEditor.Example',
  name: 'Example rule',
  weight: 100,
  element: () => import('./example-rule.element.js'),
}
```

A document control gets no properties: it observes `document` on the rules context and writes with `setDocument`. A property control gets `propertyUnique` and `propertyAlias` (properties and attributes) and uses `getProperty(propertyUnique)` and `setProperty(propertyUnique, propertyAlias, members)`. Nothing more is needed to save: the document type's Save button stores the rules. Closing the property settings without Submit discards what was changed there. Code outside this bundle creates the context token itself, with the alias `DocTypeRules.WorkspaceContext`.

A document type that is opened as an element type has no document tab; the property tab is shown for element types too. Once the document tab is there it stays while the document type is open: switching "element type" on replaces the controls with a short text, and switching it off brings them back. This is because Umbraco 17 cannot take a workspace view away (see `not-element-type.condition.ts`). The tab is gone when the element type is opened again.

Views and controls reach the context with `UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT`. They must wait for its `ready` observable: it refuses changes until the stored rules are loaded, because saving would otherwise replace them.

## Rules in the content editor

A workspace context on the document workspace (`src/effective/effective-rules.context.ts` in the client) loads the effective rules of the open document's type. It applies no rule itself: a feature consumes it and does that. `EffectiveRulesLoader` requests and keeps the rules, `CurrentDocumentRules` follows the open document; both are plain classes with unit tests. Blocks have no context of their own yet.

Code in this bundle uses the token `UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT`, which the package entry also exports; other code creates the token itself, with the alias `DocTypeRules.EffectiveRulesContext`. The context offers:

| Member | What it is |
|---|---|
| `rules` | Observable: the rules of the document's type, `undefined` while they load, after loading failed and without a document. |
| `loadFailed` | Observable: whether loading those rules failed. |
| `onApply(callback)` | Runs `callback(rules)` after every change of the open document or its type and after the rules loaded, and at once when registering while there are rules. Returns what unregisters it. |
| `forContentType(unique)` | A promise of the rules of any document type, such as the element type of a block; `undefined` when loading failed. |

Use `onApply` for anything added to the workspace, such as guard rules: the workspace drops those when it opens another document. The callback must be synchronous, remove what its earlier call added and add nothing for `undefined`.

A failed load leaves the editor without rules. It is logged to the browser console and tried again at the next change of document; the editor gets no notification, because they cannot act on it.

Rules are kept per document type for as long as the workspace is open, and nowhere else. A change made in the Settings section therefore reaches the content editor when a document is opened again after the workspace was closed (for example after switching sections).

## Database migrations

The package stores its rules in its own table (`docTypeRules`), with its own EF Core migrations history table (`__docTypeRulesMigrations`). The migrations run when Umbraco starts. Each database provider has its own migrations, in `src/code/*.Persistence.Sqlite` and `*.Persistence.SqlServer`.

After a change to the model, add a migration to both providers (from the repository root):

```
pwsh scripts/add-migration.ps1 -Name <MigrationName>
pwsh scripts/check-pending-model-changes.ps1
```

CI runs the check and fails when a migration is missing.

The persistence tests run on SQLite and on SQL Server. The SQL Server cases are skipped unless `DTR_SQLSERVER_CONNECTION` holds a server-level connection string (without a database); they create and drop their own `dtr_test_*` databases. CI sets `DTR_REQUIRE_SQLSERVER=true`, which turns a missing connection into a failure. For a local instance with Windows authentication (PowerShell):

```
$env:DTR_SQLSERVER_CONNECTION = 'Server=localhost;Integrated Security=true;TrustServerCertificate=True'
dotnet test src/
```

## Test site and E2E tests

```
dotnet run --project test-sites/Website-V17 --launch-profile single-site
```

The site runs on `https://localhost:44401` and installs itself on first start, with a SQLite database and a test-only backoffice user defined in `test-sites/Website-V17/Properties/launchSettings.json`. Delete `test-sites/Website-V17/umbraco/Data` to start from an empty database.

With the site running (in `src/test/Umbraco.Community.DocTypeRules.E2E`):

```
npm ci
npx playwright install chromium
cp .env.example .env
npm run test:e2e
```

The package has no rule control of its own yet, so the test site brings one for the tests: `test-sites/Website-V17/App_Plugins/DocTypeRulesE2E`, plain JavaScript without a build step. It adds a text input to both Rules tabs, stored as the member `e2eMarker` (which the server does not know), and writes the effective rules of the open document into a hidden element (`data-mark="dtr-e2e-effective"`). It is for testing only and never part of the package; the package check fails when it is. The site reads it at startup, so restart the site after a change to it.

The tests create their own document types and documents with unique names and delete them afterwards, so they can run repeatedly against the same site. The clean-up is automatic, and `tests/leftovers.teardown.ts` fails the run when a document type of the tests is left on the site. `tests/helpers.ts` has what they share:

- The `test` to import. It reports the browser console errors of each test, fails on an uncaught error from the package's bundle, and hands the renewed login to the next test. Without that last part the server revokes the session, so every spec file that opens the backoffice uses it.
- The API requests, made with the logged-in page. `umbracoApi` of `@umbraco/playwright-testhelpers` does not work here: it reads its token from local storage, where Umbraco 17.9 does not put it.
- `saveWithRules`, which clicks Save and requires the rules request. A test that expects rules to be saved uses it: the client recognises its own save by an internal Umbraco field, and this is what notices when that field is renamed.

## Branching

Development is trunk-based.

- `main` is the trunk and always targets the latest supported Umbraco version.
- Work happens on short-lived branches from `main`: `feature/<issue>-<slug>` or `fix/<issue>-<slug>`, merged back with a pull request.
- An older Umbraco version lives on a `release/v<major>` branch (for example `release/v17`), created when `main` moves to the next Umbraco major. Fixes for that version are pull requests into that branch.

Pull request titles follow `Area: Description (closes #issue)`, with `Fixes #issue` on its own line in the body. Commit messages follow Conventional Commits (`feat(core): ...`, `fix(client): ...`).

## Versions and releases

Versions come from git through [Nerdbank.GitVersioning](https://github.com/dotnet/Nerdbank.GitVersioning). `version.json` sets major and minor; the major is the Umbraco major. The patch number is the number of commits since `version.json` last changed, so you never edit a version by hand.

| Workflow | Runs on | Result |
|---|---|---|
| `pr-validation.yml` | Pull requests into `main` or `release/v*` | Build, tests, package check and E2E tests. Publishes nothing. |
| `ci.yml` | Pushes to `main` or `release/v*` | The same checks, then a prerelease package (`17.0.<n>-g<commit>`) on NuGet. |
| `release.yml` | Started by hand on `main` or `release/v*` | The same checks, then the stable package (`17.0.<n>`) on NuGet, the git tag `v17.0.<n>` and a GitHub release with generated notes. |

To release: open the Actions tab, choose **Release**, pick the branch and run it. When a run fails halfway, use **Re-run failed jobs** on that same run: steps that already succeeded are skipped. Do not start a new run after more commits were merged, because that builds a new version and the half-released one never gets its tag and release.

To raise the minor version, change `version.json` in a pull request.

## Coding rules

- Follow `src/.editorconfig` and StyleCop. The build must have 0 warnings.
- Apply SOLID, DRY and YAGNI.
- Keep classes `internal sealed` unless they need to be public or are meant as an extension point.
- Database code uses EF Core and supports both SQLite and SQL Server.
- Write unit tests for server and client code, Umbraco integration tests where they fit, and E2E tests for what an editor sees. Write the test first and watch it fail.
- Check the Umbraco source for the version you target before you decompile or guess.
- Rule configuration is saved with the document type's Save button. Never add a separate save button.
- Update `README.md`, the docs, this file and `CLAUDE.md` in the same change as the code they describe.
