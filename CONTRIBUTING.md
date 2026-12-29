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
| `scripts` | Adding EF Core migrations and checking for missing ones. |
| `docs/extending.md` | How to add a rule: controls, stored data, the content editor and the server. |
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
pwsh ../.github/scripts/tests/check-package.tests.ps1
```

The build must finish with 0 warnings; CI builds with `-warnaserror`. The package check fails when the package misses an assembly, the client bundle, the icon or the readme, or holds test-only files; the last command tests the check itself.

Without a SQL Server connection, `dotnet test` skips the SQL Server cases; see [Database migrations](#database-migrations).

Package versions are pinned by `packages.lock.json` files. When you add or update a package, run `dotnet restore --force-evaluate` in `src` and commit the changed lock files.

## Management API

The package has its own API under `/umbraco/doctyperules/api/v1`, for signed-in backoffice users. With the test site running, its OpenAPI document is at `https://localhost:44401/umbraco/swagger/doctype-rules/swagger.json`.

| Request | Needs access to | What it does |
|---|---|---|
| `GET /document-type/{key}` | Settings section | The rules of a document type, with warnings. |
| `PUT /document-type/{key}` | Settings section | Replaces them. |
| `GET /effective?key=...&key=...` | Content section | The rules that apply to content of the given document types, including those of compositions. At most 40 keys per request, because of the URL length a default IIS accepts. |
| `GET /protected-types` | Content section | The keys of the document types that have Prevent unpublish and of those that have Prevent delete. |
| `GET /user-groups` | Settings section | The alias and name of every user group, for the pickers. |

The client calls it through a generated TypeScript client in `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/src/api`, which is committed and never edited by hand. The generator (`@hey-api/openapi-ts`) stays in the range `@umbraco-cms/backoffice` peer-requires (`^0.85.0` for 17.0): with another version `npm ci` fails. Regenerate it after a change to the API: start the test site, then run (PowerShell, in the client folder)

```
$env:NODE_TLS_REJECT_UNAUTHORIZED = '0'
npm run generate-client
```

The variable turns off certificate checks for the self-signed development certificate. Set it in that shell only and close it afterwards. Set `OPENAPI_URL` to generate from another site. The requests (`src/rules/rules.requests.ts`) go through Umbraco's own HTTP client, `umbHttpClient`, which has the server URL, the authentication and the handling of an expired session.

## Saving rules in the backoffice

Rules have no save button. A workspace context on the document type workspace (`src/rules/rules-workspace.context.ts` in the client) holds the edited rules and sends them after Umbraco reports that it saved the document type. The logic is in four plain classes with unit tests; the context only connects them to Umbraco:

| Class | Does |
|---|---|
| `RulesDraft` | Holds the edited rules next to the stored ones, and moves property rules to the key the server kept. |
| `RulesSaveCoordinator` | Saves changed rules after a create or update, one save at a time. A failed save keeps the rules for the next one and shows a message with the document type's name, until the editor dismisses it or the rules are saved. When the document type is saved in another open workspace, it reloads the rules, or keeps edited ones and warns. |
| `OwnSaveCheck` | Tells the workspace's own save from one in another workspace, and reports when it cannot. |
| `UnsavedRulesGuard` | Asks before leaving when only rules changed. When Umbraco has changes too, Umbraco asks. |

### Adding a rule

[docs/extending.md](docs/extending.md) describes the two extension types, the element contract, the stored data, the content editor and the server side. A rule is saved by the document type's Save button; the save path needs no change.

Controls reach the context with `UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT`. The context refuses changes until the stored rules are loaded, and the two Rules tabs render controls only then.

Once the document type's Rules tab is there, it stays while the document type is open: switching "element type" on leaves only the controls for element types (the package has one: tabs and groups), and switching it off brings the others back. This is because Umbraco 17 cannot take a workspace view away (see `not-element-type.condition.ts`).

## Rules in the content editor

A workspace context on the document workspace (`src/effective/effective-rules.context.ts` in the client) loads the effective rules of the open document's type. It applies no rule itself: a feature consumes it and does that. A second context on the block workspace (`block-rules.context.ts`) does the same for the content and the settings of a block; it gets the rules from the page's context. The logic is in plain classes with unit tests:

| Class | Does |
|---|---|
| `EffectiveRulesLoader` | Requests the rules and keeps them. |
| `CurrentDocumentRules` | Follows the open document, or the element type of one part of a block, and runs the callbacks of the features. |
| `EffectiveRulesTarget` | What a feature gets to apply its rules to: a page, or the content or settings of a block. |
| `PropertyRuleApplier` | Puts the decisions of the features on Umbraco's property guards, and keeps the properties away while the rules load. |
| `BlockPropertyListHold` | Works around a defect in Umbraco's property list of a block. |

How a feature uses them is in [docs/extending.md](docs/extending.md#rules-on-properties-and-blocks).

Hide and read-only per user group (`src/groups`) is such a feature. It is a tidy-screen feature, not access control.

Conditional display (`src/show-when`) is a feature on top of them. Its conditions are evaluated in the browser. The same evaluator exists on the server, for conditional mandatory (below). Both run every case of `src/test/condition-cases.json`, in Vitest and in NUnit. Add a case there first when you change one of them, see it fail, and change both. `npm test` does no type checking: `npm run build` does, also for the test that compares the hand-written types with the generated client.

Conditional mandatory (`src/mandatory-when`, and `Mandatory` in `*.Infrastructure`) uses the same conditions, but unlike the two features above it is enforced on the server. The package puts its own class around Umbraco's `IPropertyValidationService`, which every way to publish goes through. In the browser it switches Umbraco's own mandatory on for the fields on the screen, and adds a message for a page's fields that are not. Whether a property is mandatory now is decided twice as well, with one table that both sides run: `src/test/mandatory-cases.json`. What is empty has no shared table: the server asks Umbraco, and `MandatoryWhenEmptyValueTests` publishes a value of each kind to show what the answer is. Compare it with `isEmptyValue` in `mandatory.ts` when you change that function.

Code in this bundle uses the token `UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT`, which the package entry also exports; other code uses the alias `DocTypeRules.EffectiveRulesContext`. Its members and the rules for `onApply` callbacks are in [docs/extending.md](docs/extending.md#read-the-rules-in-the-content-editor).

A failed load leaves the editor without rules. It is logged to the browser console and tried again at the next change of document; the editor gets no notification, because they cannot act on it.

Rules are kept per document type for as long as the workspace is open, and nowhere else (see [Known limits](#known-limits)).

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
$env:DTR_REQUIRE_SQLSERVER = 'true'
dotnet test src/
```

## Test site and E2E tests

```
dotnet run --project test-sites/Website-V17 --launch-profile single-site
```

Build the client first. The site runs on `https://localhost:44401` and installs itself on first start, with a SQLite database and a test-only backoffice user defined in `test-sites/Website-V17/Properties/launchSettings.json`. Delete `test-sites/Website-V17/umbraco/Data` to start from an empty database.

The site uses the [Clean starter kit](https://www.nuget.org/packages/Clean), which installs document types, content and media on first start, so there is something to try rules on. Its views and assets under `Views` and `wwwroot` are committed; `Views/_ViewImports.cshtml` is ours and the front end does not compile without it.

With the site running (in `src/test/Umbraco.Community.DocTypeRules.E2E`):

```
npm ci
npx playwright install chromium
cp .env.example .env
npm run test:e2e
```

`tests/protection.spec.ts` covers the protection rules, `tests/display.spec.ts` the hide rules, `tests/creation.spec.ts` the creation restrictions, `tests/show-when.spec.ts` conditional display, `tests/mandatory-when.spec.ts` conditional mandatory and `tests/property-rules.spec.ts` the groundwork for the property rules. `tests/block-guard.spec.ts` checks that a property in a block follows Umbraco's view guard; run it for every Umbraco version, its comments say what a failure means. The three tests in `tests/mandatory-when.spec.ts` whose name starts with "limit:" pin known limits: when one fails on a new Umbraco version, the limit may be gone. After a rebuild of the client, restart the test site before running them: the names of the bundle's files change and the running site keeps serving the old list. To test the extension points without depending on a rule, the test site brings its own control: `test-sites/Website-V17/App_Plugins/DocTypeRulesE2E`, plain JavaScript without a build step. It adds a text input to both Rules tabs, stored as the member `e2eMarker` (which the server does not know), and writes the effective rules of the open document into a hidden element (`data-mark="dtr-e2e-effective"`). Two probes next to it, also without a rule of the package: `hide-probe.js` is a feature that hides every property with the member `e2eHide`, on pages and in blocks, and registers a control for element types when a test asks for it; `block-guard-probe.js` puts a rule directly on the guard of an open block. All of it is for testing only and never part of the package; the package check fails when it is. The site reads it at startup, so restart the site after a change to it.

`tests/group-rules.spec.ts` covers hide and read-only per user group, with two users: the administrator and a user in a group of its own. The `restricted` fixture of `tests/helpers.ts` makes that group and user and logs in, in a browser context of its own; `logInAs` does the same for a group you made. They are deleted after the test, and the teardown fails on a user or group that is left. Umbraco refuses to delete a user who has logged in, so the test site has a test-only endpoint for that: `DocTypeRulesE2E/DeleteTestUserController.cs`, for administrators and only for users whose name starts with `DTR E2E `. It is compiled into the test site, not into the package. The passwords of the test users are made per run. The trace of a failed test holds the password that was typed, and CI uploads the traces.

The tests create their own document types, data types, languages and documents with unique names and delete them afterwards, so they can run repeatedly against the same site. The clean-up is automatic, and `tests/leftovers.teardown.ts` fails the run when one of them is left on the site. Now and then the site stops answering while it deletes a document type (SQLite error 517, `SQLITE_BUSY_SNAPSHOT`); restart it, delete the items whose names start with `DTR E2E` and the language the tests added (never the database), and run the tests again. A clean-up step that fails is done again by the next test, so in CI, where a failed test runs once more, the stall alone does not leave items for the leftovers check. It also happens while the site creates a page: a memory dump showed the same error under Umbraco's `ContentRelationsUpdate`, and every later `POST document` waited. No code of the package was on a stack; what wrote at the same moment is not known. The test that moves the only page of a type failed 2 of 17 runs. In the one trace that was read, the move was not answered; the cause is not known. No full run on the branch of conditional mandatory was free of failures (GitHub issue 27): in the last one 160 tests passed and 2 failed, and both passed twice on a restarted site. `tests/helpers.ts` has what they share:

- The `test` to import. It reports the browser console errors of each test, fails on an uncaught error from the package's bundle, and hands the renewed login to the next test. Without that last part the server revokes the session, so every spec file that opens the backoffice uses it.
- The API requests, made with the logged-in page. `umbracoApi` of `@umbraco/playwright-testhelpers` does not work here: it reads its token from local storage, where Umbraco 17.9 does not put it.
- `saveWithRules`, which clicks Save and requires the rules request. A test that expects rules to be saved uses it: the client recognises its own save by an internal Umbraco field, and this is what notices when that field is renamed.

## Known limits

Rules and saving:

- Changes made to rules in another browser tab or by another user are not detected. The last save wins, as in Umbraco's own editor.
- When the same document type is open twice in one window, a save in one reloads the rules in the other, or keeps its edited rules and warns.
- If saving the rules fails after the editor left the document type, or in a document type dialog (which closes on save), the edited rules are lost. An error that names the document type says so and stays until it is dismissed.
- If loading the rules of a document type fails, they cannot be edited until the page is reloaded.
- A stored record that cannot be read is logged and reads as no rules, so it restricts no creation, except for Prevent unpublish and Prevent delete: see below. Saving changed rules for that document type replaces it.
- After "element type" is switched on for an open document type, its Rules tab stays and shows only the controls for element types. A type opened as an element type has the tab too, because the package has a control for element types.
- Warnings are refreshed when the rules are loaded and after every save of the document type. When that fails after a save without a rule change, the earlier warnings stay and the console says so.

Prevent unpublish and Prevent delete, what editors see:

- The menus are decided by the page's own document type. The actions on a page above a protected page, the bulk actions, Empty recycle bin and Unpublish at stay visible; the server refuses. Bulk Unpublish shows Umbraco's success message also when pages were refused.
- A rule changed by another user or in another browser tab is not seen by the menus until a refresh: they keep which document types are protected, and only a save in the same tab makes them ask again. A menu that is already built is also not updated when another user or tab publishes or unpublishes the page. Until then a menu can offer an action that the server refuses, or miss one that is allowed. Bulk publish has not been tried in the browser.
- The actions are shown while the rules load and when loading fails.
- Umbraco creates the actions of a page, with their conditions, for every tree item and collection row or card in view, not when a menu opens. So the condition runs per visible page:
  - One request tells which document types are protected. When none has the rule, nothing else is asked.
  - Otherwise each visible page whose item Umbraco has not cached costs one item request, whatever its own type. These requests are not batched. With 40 children in view that is 40 requests.
  - For Trash on a page whose type has Prevent unpublish but not Prevent delete, the published state is asked from the server too: one more request per visible page, again when the children of a page or of the content root are reloaded.

Prevent unpublish and Prevent delete, server:

- Code that suppresses notifications, and direct database changes, are not stopped.
- A refused scheduled unpublish is not retried. Umbraco clears the date and only the log shows the refusal.
- A document type whose stored rules cannot be read counts as having both rules (logged as an error). Its Rules tab shows both rules off, and the refusal says to switch the rule off. To repair it, switch a rule on, save, switch off what is not wanted and save again. Saving without a change does not repair it. Any other rules in the record are lost.
- When the rules table cannot be read on a running site, unpublishing and deleting fail for every page; a publish still works. Until Umbraco has finished starting, its migrations included, nothing is protected in that case.
- Moving a protected published page under an unpublished page, and deleting a language of a protected page, are not refused.
- Emptying a large recycle bin costs one count query per top-level page in the bin when a document type has Prevent delete.
- Deleting a document type with pages loads all those pages, with their properties, and can run two count queries for each. This only happens while some document type has a rule.
- Two document types deleted at the same moment can deadlock on SQL Server. One deletion fails with an error; no page loses its protection.
- Umbraco 17.0.0 reports success for a refused document type deletion. The type and its pages stay; what the backoffice shows there has not been checked.

Hide preview button and Hide links:

- Backoffice only. The server stores the two members and does nothing with them; a preview address and Umbraco's API still give what the editor no longer shows.
- The condition `DocTypeRules.Condition.NotHiddenByRules` is not permitted until the effective rules of the open page's type are known, so the Save and preview button and the Links box appear a moment after the rest of the editor on every page. When loading fails they are shown.
- The condition depends on the package's effective rules context in the document workspace. If that context does not start (not: if its request fails), the button and the box stay away on every page. There is no timeout; `tests/display.spec.ts` fails when it happens.
- An open content editor does not follow a rule change made in another tab, by another user or in the document type dialog opened from the page's Info tab, until the Content section is left or the browser is refreshed.
- Umbraco 17.0.0 to 17.4.1 were not read. The conditions are appended to `Umb.WorkspaceAction.Document.SaveAndPreview` and `Umb.WorkspaceInfoApp.Document.Links`; where an alias does not exist, that rule does nothing.
- Umbraco 18 adds a box with redirects to the Info tab (`Umb.WorkspaceInfoApp.Document.RedirectManagement`). Whether Hide links hides it is decided with Umbraco 18 support.
- In `tests/display.spec.ts`, a page that hides both has nothing visible that proves its rules arrived; those two checks wait for the rules response and one second.

Tests of the protection rules:

- CI runs the query and handler tests on SQLite only. The query tests were run once by hand on SQL Server; the handler tests have not been.
- There is no E2E test for bulk Unpublish, Empty recycle bin, the schedule dialog or multi-language pages.
- One E2E run had a transient 404 (`ContentTypeNotFound`) on creating a page right after its document type was created. It did not happen again in four full runs. The cause is unknown and there is no retry.
- In one full E2E run, the menu of a trashed page did not offer Umbraco's own Restore action ("a protected page does not offer unpublish, trash and delete"), although the server had answered every request. The file passed when it was run again. The cause is unknown.

Creation restrictions (what editors see is in the [README](README.md#creation-restrictions)):

- A refused duplicate or move of one page shows the editor no message: the server answers 400 "Operation not permitted", and Umbraco turns its error notification off for these requests. Restore and the actions on several pages show Umbraco's general text. A message of the package here is a possible follow-up.
- Two creates at the same moment can both succeed; nothing is locked.
- A move or restore does not check the restricted pages below the moved page.
- A new page that code saves in one batch with its new, unsaved parent is only checked for "once in CMS": the parent has no id yet.
- A move through `IContentEditingService` outside a Management API request counts the moving page itself and can be refused.
- Rules that cannot be read restrict nothing. A count query that fails in the content type filter lets its type through and is logged, so the create dialog keeps working; in the notification handler it fails the operation.
- `creation` keeps no unknown members, unlike the rest of a rule set.
- Removing a deleted boundary type reads and saves a rule set without a lock: a save of the same rules at that moment can be lost.
- A batch save under "once under an ancestor" looks the boundary page up twice per new page.
- Blueprints are not counted.

Tests of creation restrictions:

- The count query tests run on SQLite, in CI too. The integration tests take their database from `DatabaseType` in `appsettings.Tests.json`; `DTR_SQLSERVER_CONNECTION` does not change it. To run them on SQL Server LocalDB, set the environment variable `Tests__Database__DatabaseType` to `LocalDb` first. Do that after a change to the query.
- A refused move and restore, the actions on several pages and the message of a partial copy have no browser test.
- There is no API test that moves a page of a "once under an ancestor" type within one boundary.

Content editor:

- Effective rules are cached per document type while the content editor stays open. A rule changed in the Settings section, or in the document type dialog opened from the Info tab, shows only after leaving the Content section or refreshing the browser.
- On the first page of each type in an open content editor, the properties appear when the effective rules of that type have arrived, also when the type has no rules. It takes 3 seconds at most. When loading fails they appear at once. The element types of blocks work the same.
- Document blueprints have no effective rules: rules do not apply in the blueprint editor.

Blocks in the content editor (tested on Umbraco 17.9.0):

- In a block grid with inline editing, Umbraco renders the first property of a block itself, without asking the property guards. A rule cannot hide it or make it read-only there; it does in the block's dialog.
- A block in the rich text editor has no inline editor. Rules apply in its dialog.
- A block, inline or in a dialog, shows no properties until its structure has loaded. When a composition of its element type fails to load, that takes 10 seconds, and again each time the language of the open block changes.
- With a structure that takes longer than 10 seconds, a hidden property can show until the structure has arrived.
- An inline block that was dragged to another place no longer follows a rule that changes: what was hidden stays hidden. Closing and opening the block does not help; leaving the Content tab and coming back does. Umbraco destroys the contexts of the moved block and does not create them again. `tests/property-rules.spec.ts` has a `test.fixme` for it.
- An inline block that is dragged while its properties are still held back (its structure is loading, or its structure or language just changed) stays without properties until the editor leaves the Content tab and comes back.
- After the structure or the language of an open block changed, that block no longer follows changes to its element type until it is reopened: to refresh the fields, the package makes Umbraco mark the type as edited in that block.
- When the structure or the language of an open block changes, its fields are created again; a field that has the focus loses it.

Hide and read-only per user group (what editors get is in the [README](README.md#hide-and-read-only-per-user-group)):

- A tidy-screen feature, not access control. Nothing is enforced on the server.
- A hidden property is still validated, by its pattern and by its property editor.
- The controls follow the stored rules, also when the same document type is saved in another open workspace. A click at the very moment of such a change still changes only the user group that was clicked.
- The user groups in the pickers are requested once per browser page. A failed request is tried again by the next picker.
- After a tab or group was removed, a change to the document type does not reach the open page. With the rule gone, the tab or group comes back when Umbraco loads the structure again.
- A tab or group that is not saved yet and has no properties is not kept by Umbraco, and its rule goes with it.
- Removing tabs and groups uses `structure.removeContainer`, which is not a documented extension point. Run `tests/group-rules.spec.ts` for every Umbraco version.
- Umbraco's own error "Sorter could not find the container element" is in the browser console now and then during the tests.

Conditional display (what editors see is in the [README](README.md#conditional-display)):

- Backoffice only, and not access control. A hidden property keeps its value, is published and is still validated by its pattern and its property editor.
- Exactly one condition per property. The stored shape is a list, so that more can come later.
- A condition keeps no unknown members, unlike the rest of a property section.
- A property that depends on a number field follows when the editor leaves the field, because Umbraco's number editor writes its value then. Umbraco's text editors write it with every key.
- A new property with a default value, on a page that was made before the property existed: the editor evaluates the default it shows, while the stored value is empty until the page is saved.
- The dragged inline block, the first property in a block grid with inline editing and blocks in the rich text editor: see "Blocks in the content editor" above.
- A stale rule on a composition counts when circles are looked for, also when it is ignored in the content editor. It can refuse a save; the message names the properties.
- A stored rule that no longer fits its trigger (another property editor, another variation) is ignored in the content editor, but every save of the rules sends the whole set, so the server refuses the rules of that document type until the rule is changed or removed. A rule on a property that became mandatory is the exception: it is accepted.
- Every save of a document type reads all document types, to find those that use the saved one as a composition.
- The evaluators in the browser and on the server differ for some rare values that no case in the table pins: numbers with more digits than a double holds exactly (above 2^53), list entries that are objects, numbers below 0.000001 read as text (`1e-7` in the browser), and upper and lower case of polytonic Greek and of letters that are new in Unicode. For conditional mandatory both are used, so for such a value the editor can see a mark that the server does not enforce, or the other way around.
- `observeValue` of the effective rules target keeps one lookup for every subscription that ended, on the values of the open workspace (`createObservablePart` of Umbraco shares its last value and never lets go). They add up slowly in a long session, for each time the rules or the languages change. The decisions stay right.
- The integration test for a trigger that is removed from a composition runs with Umbraco's repository caches off, so it cannot notice a stale list of document types. It passed once by hand with the caches on.

Conditional mandatory, server (what editors see is in the [README](README.md#conditional-mandatory)):

- The class around Umbraco's validation is put there when the package's composer runs. A composer that registers `IPropertyValidationService` later replaces it, and the rule is then not enforced. The log has a warning at start-up (`MandatoryEnforcementCheck`). It says "could not confirm", because a class that creates the one it wraps only when it needs it looks the same as a replacement.
- Rules that cannot be read make nothing mandatory: an error in the log, and Umbraco's own validation decides. They are read again after 30 seconds, so after the cause is gone it can take that long before the rule is enforced again. Rules of a type that were read before stay in force.
- A property whose check fails is not mandatory through this rule, with an error in the log; the other properties are still judged. The blocks of one block property are checked together: when a property editor throws on one value in them, the other findings in that block property are lost too.
- It is stricter than Umbraco's own mandatory in these cases:
  - Fields in blocks on a page without languages, when code, a schedule or a publish with descendants publishes it. Umbraco 17.0.0 publishes a page with an empty mandatory field there.
  - The settings of blocks in the areas of a block grid.
  - A field that does not vary, in a block list that all languages share, when another language than the default one is published first.
  - A field that varies, in a block on a page or in a block that does not vary.
  - A publish of all languages at once from code (`*`) checks every language the page has.
  - The default language, when it is not marked as mandatory and the page is published already: the fields that do not vary are checked with it.
- In these cases the backoffice is refused without a marked field, because Umbraco's validation looks at the field in another way or not at all:
  - The settings of a block in a grid area.
  - A field that does not vary by language, in a block, when another language than the default one is published first, or when the block list has a value per language.
  - A field that varies and whose value is stored without a language: in a block on a page without languages, or in a block inside a block that does not vary.
  - Tags in a block from which the last tag was removed, when they are stored as a list with one empty text.
- When Umbraco reports only something about the whole value, such as too many blocks, the empty field in it is marked at the next attempt. The same for a second block that gets the same number in another language.
- Umbraco numbers only the blocks that exist for the language, while the backoffice looks that number up in all blocks. So with a block that was not created for the language before the empty one, the wrong block is marked. This is a defect of Umbraco and happens with its own mandatory too.
- Umbraco 17.4.2 removes values without a language from fields that vary when it publishes a shared block value per language (read in the source, not tried). A field in a nested block that was saved that way can be filled, pass the check and be missing on the website. The package cannot change that.
- A toggle that is off in a block is refused by the validation the backoffice asks for, while the publish itself accepts it. So code and schedules publish it. It is the same for a toggle that is always mandatory.
- Values that vary by segment are not looked at.
- A page can be live in another language with the field empty while the rule holds, when the trigger does not vary by language and the field does: publishing one language makes the trigger live for all of them, and only the published language is checked. And a publish of one language judges the trigger in the draft, also when the live value differs. The [README](README.md#languages-and-blocks) has an example and what to do about it.
- After a property of an element type changed from varying to invariant, a leftover value of the default language in a block can hide that the live value is empty, when only another language is published.
- The rule is checked in the blocks of media items and members too, because Umbraco uses the same validation there. The editor shows no mark beforehand. Read in the source, not tried.
- A new property with a default value, on a page that was made before the property existed: the editor goes by the default it shows, code and schedules by the stored value, which is empty until the page is saved.
- On a site with at least one such rule, block values are parsed once more when a page is published. The conditions of each type are kept (`ConditionalMandatoryRules`) until rules, a document type or a data type change, and for at most five minutes. A site without the rule pays nothing per page. Measured with `MandatoryWhenTimingTests`, which runs by name only: 199 pages with three blocks each, 42 document types, SQLite, Umbraco 17.0.0, medians of nine rounds in two runs. A publish with descendants takes 618 and 635 ms without a rule and 640 and 653 ms with one. Before the conditions were kept it was 589 and 628 ms, and 670 and 743 ms.
- What is kept can be wrong for a short time in rare cases, five minutes at most: after a transaction that changed a document type and was rolled back, when a page was validated in it; or when a page is published in the same transaction as such a change. Umbraco 17.0 itself keeps the old property editor of a data type for some minutes after it is changed, also without this package. Other servers follow when they handle Umbraco's cache instructions.

Conditional mandatory, content editor:

- The marks were run in a browser on Umbraco 17.9 only. For 17.0 to 17.8 they rest on Umbraco's source and on unit tests.
- A message can show after a plain Save, because Umbraco runs its validation then too. The save is never stopped.
- Umbraco 17.0.2 does not tell a validator which languages are published, so there the package marks a field on a tab that is not open only when it does not vary by language. A field that varies then only has the refusal, and so does an upload field that varies, also when it is on the screen (read in the source, not run). Umbraco 17.4.2 tells which languages are published, and those are judged.
- A field that was opened from the badge of its tab says "Value cannot be empty" until it is filled, also when its editor has a text of its own. In a block nothing puts that message back: a tags field on another tab of a block may lose its message when its tab is opened again, until the next submit or publish (follows from the source, not tried).
- A property editor of another package without `checkValidity` gives the refusal and the badge of the tab, but no text on the field. It is the same for Umbraco's messages from the server.
- When the condition stops, the messages of Umbraco's editor and of the server on that exact field are removed, on a page and in both parts of a block. A message that stays would make the page impossible to publish, or a block dialog impossible to submit. What it costs:
  - A message about something else on that field, such as too long or too few items, goes too. The server gives it again at the next publish.
  - A check that only the editor of another package does in the browser is not repeated until the field is opened again.
  - A message about something else that comes after the condition stopped, while the field is still on the screen, can go too when the editor leaves the tab.
- A property that becomes mandatory in Umbraco while the rule holds in an open page can lose its asterisk when the condition stops. The server still refuses.
- The two condition boxes in the property settings do not follow rules that are loaded again while they are on the screen.
- With two languages side by side, the browser console can have the uncaught error "Maximum call stack size exceeded". It comes from Umbraco's badges on the tabs and also happens without rules of this package. No effect on the page was seen.

API and extensions:

- `GET /effective` takes at most 40 keys per request. The client splits a longer list into several requests.
- The package ships no TypeScript declaration files, so other packages get no typings for the extension types and contexts.

Umbraco versions:

- The client tells its own save from another workspace's by an internal Umbraco field, `_workspaceEventUnique`. It must be checked again for each Umbraco version: if it is renamed, rules are no longer saved after an update. The browser console then has one error that names the field, and an editor who saves a document type with changed rules is told that the rules were not saved. The changes stay in the open document type. The E2E tests that use `saveWithRules` fail then.
- The unit tests of `src/mandatory-when` import Umbraco's validation controller by its path in `node_modules`, because the public module does not load in Vitest. An update of `@umbraco-cms/backoffice` can move it.
- What conditional mandatory needs on Umbraco 18 is in the [spec for Umbraco 18](docs/superpowers/specs/2026-12-25-13-umbraco-18-design.md).
- The query that reads the pages of a document type (`ProtectedContentQuery`) uses the `IDocumentRepository.GetPage` overload with six arguments, the only one in Umbraco 17.0.0. It is obsolete in 17.4.2 and removed in 19, so it must change on the Umbraco 19 branch.

## Order of the property rules

Specs 6 (hide and read-only per user group), 7 (conditional display) and 8 (conditional mandatory) build on the groundwork of spec 5a, and all three are built. Spec 8 uses the condition model and evaluator of spec 7. A new property rule adds lines to the same files (the rules classes, their models and mapper, `en.ts`, the package check, the docs, the generated client): add your own and do not reorder. After a merge of two branches that do so, generate the client again and compare the chunk names of a build with the package check.

## Branching

Development is trunk-based.

- `main` is the trunk and always targets the latest supported Umbraco version.
- Work happens on short-lived branches from `main`: `feature/<issue>-<slug>` or `fix/<issue>-<slug>`, merged back with a pull request.
- An older Umbraco version lives on a `release/v<major>` branch (for example `release/v17`), created when `main` moves to the next Umbraco major. Fixes for that version are pull requests into that branch.

Pull request titles follow `Area: Description (closes #issue)`, with `Fixes #issue` on its own line in the body. Commit messages follow Conventional Commits (`feat(core): ...`, `fix(client): ...`).

## Versions and releases

Versions come from git through [Nerdbank.GitVersioning](https://github.com/dotnet/Nerdbank.GitVersioning). `version.json` holds the version that is released next, with a prerelease label: `17.0.0-beta.{height}`. The major is the Umbraco major. Every build before the release is a prerelease of that version, numbered by the commits since `version.json` last changed: `17.0.0-beta.<n>.g<commit>`. A release publishes the version without the label (`src/Directory.Build.targets` drops it when `PublicRelease` is true).

| Workflow | Runs on | Result |
|---|---|---|
| `pr-validation.yml` | Pull requests into `main` or `release/v*` | Build, tests, package check and E2E tests. Publishes nothing. |
| `ci.yml` | Pushes to `main` or `release/v*` | The same checks, then a prerelease package (`17.0.0-beta.<n>.g<commit>`) on the MyGet feed `dawoe-umbraco`. Needs the repository secret `MYGET_API_KEY`. |
| `release.yml` | Started by hand on `main` or `release/v*` | The same checks, then the stable package (`17.0.0`) on NuGet, the git tag `v17.0.0`, a GitHub release with generated notes, and a pull request that raises `version.json` to the next patch (`17.0.1-beta.{height}`). |

To release: open the Actions tab, choose **Release**, pick the branch and run it. When a run fails halfway, use **Re-run failed jobs** on that same run: steps that already succeeded are skipped. A new run from a later commit is refused while the version's tag is on another commit.

After a release, merge the pull request **chore: raise the version to …** that the workflow opened; until then every build still carries the released version number and a second release is refused. GitHub does not run the pull request checks on a pull request opened by a workflow: close and reopen it to start them. The workflow can only open it when the repository setting **Settings → Actions → General → Allow GitHub Actions to create and approve pull requests** is on; otherwise that last step fails and you raise `version.json` by hand.

To raise the minor version instead, change `version.json` in a pull request (for example to `17.1.0-beta.{height}`).

## Coding rules

- Follow `src/.editorconfig` and StyleCop. The build must have 0 warnings.
- Apply SOLID, DRY and YAGNI.
- Keep classes `internal sealed` unless they need to be public or are meant as an extension point.
- Database code uses EF Core and supports both SQLite and SQL Server.
- Write unit tests for server and client code, Umbraco integration tests where they fit, and E2E tests for what an editor sees. Write the test first and watch it fail.
- Check the Umbraco source for the version you target before you decompile or guess.
- Rule configuration is saved with the document type's Save button. Never add a separate save button.
- Update `README.md`, the docs, this file and `CLAUDE.md` in the same change as the code they describe. The package has its own short readme, `src/assets/readme.md`, shown on NuGet: it lists what the package does and links to the repository. Update it when a rule is added or changes what it does; it has no relative links or images, which NuGet does not show.
