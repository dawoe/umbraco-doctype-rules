# Foundation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Store, serve and edit a rules record per document type, saved by the document type's own Save, so that each feature spec only adds its fields, its controls and its enforcement.

**Architecture:** One EF Core row per document type holds a versioned JSON document. An internal service reads, validates, writes and merges it; a cache refresher keeps all servers in step. Three Management API endpoints expose it. In the backoffice a workspace context on the document type workspace holds a draft and saves it after Umbraco reports the document type saved; two container views render controls that features register as extensions.

**Tech Stack:** .NET 10, Umbraco 17, EF Core 10 (SQLite and SQL Server), NUnit, Moq, TypeScript, Lit, Vitest, `@hey-api/openapi-ts`, Playwright.

**Spec:** `docs/superpowers/specs/2026-12-25-02-foundation-design.md` (parent: `2026-12-25-doctype-rules-overall-design.md`).

**Reference:** `C:\forks\umbraco-page-not-found-tracker`, branch `v17/develop`. Read files with `git -C C:/forks/umbraco-page-not-found-tracker show v17/develop:<path>`. Paths below that start with `ref:` are in that repository. `PNFT` stands for `Umbraco.Community.PageNotFoundTracker`, `DTR` for `Umbraco.Community.DocTypeRules`.

## Global Constraints

- Branch `feature/3-foundation`. Pull request title `Foundation: Rule storage, API and document type editor (closes #3)`, body contains `Fixes #3`.
- Umbraco floor stays `[17.0.0,18.0.0)`. Check the Umbraco 17.4.2 source in `C:\forks\Umbraco-CMS-release-17.4.2\Umbraco-CMS-release-17.4.2` before guessing an API; when 17.0.0 lacks an API that 17.4.2 has, record it in the ledger and use what 17.0.0 has.
- Every C# file starts with the licence header. Build ends with 0 warnings. Classes are `internal sealed` unless a provider project or a test must see them.
- Tests first. `dotnet test src/` and the client `npm test` are green at the end of every task.
- No user-facing rule is added. No separate save button. Texts go through Umbraco localization (English).
- User groups are stored by alias, document types, properties and containers by key.
- Update `README.md`, `CONTRIBUTING.md` and `CLAUDE.md` in the task that changes what they describe.
- After adding a package: `dotnet restore --force-evaluate` in `src`, commit lock files. A new assembly-level file in the package goes into `check-package.ps1` and its test.

## Decisions made in this plan (not in the spec)

1. **Migrations run from a notification handler**, not from a background service as in the reference: `UmbracoApplicationStartingNotification` at run level, awaiting `Database.MigrateAsync`. The table exists before the first request, so there is no "pending" state for the API to handle. A failure is logged and the site keeps starting.
2. **Only stored records are cached.** Effective rules are merged on request from cached records and Umbraco's own content type cache. A composition change then needs no invalidation of the types that use it.
3. **Unsaved-changes guard is the package's own** `willchangestate` listener that opens Umbraco's discard-changes modal. Umbraco 17 has no public way to mark the document type workspace as changed. Umbraco sends its PUT and fires the updated event even when its own data is unchanged, so a rules-only change is still saved by the Save button.
4. **Feature controls are registered as extensions** of two package-defined extension types and rendered with `umb-extension-slot`. The draft is reached through a context token. This is how the E2E tests get a control without shipping one: a marker extension lives in the test site only.
5. **Group resolution has its seam but no logic yet.** The effective-rules call receives the user's group aliases; spec 6 adds the first rule that uses them.
6. **Property rules are re-keyed by alias after a save.** The server keeps the old key when a property is deleted and re-added with the same alias before saving.

## Review Focus

1. **Rules saved for a document type that does not exist** (client saves before Umbraco's create finished, or the create was rejected): the PUT answers 404 and nothing is stored. Tests in Task 4 and Task 9.
2. **Two servers save the same new record at once:** the second insert hits the unique index and must end as an update, not an error. Test in Task 2.
3. **Unknown JSON sections** written by a newer build survive a read and write by this build, on the server and in the client draft. Tests in Task 2 and Task 6.
4. **A failed rules save** leaves the draft dirty, shows an error that names the rules, and the next Save retries it. Tests in Task 6 and Task 9.
5. **Leaving the workspace with only rule changes** prompts once (not twice when Umbraco's data also changed) and "stay" keeps the draft. Tests in Task 6 and Task 9.

---

### Task 1: Storage on SQLite and SQL Server

**Files:**
- Create in `src/code/DTR.Core/Persistence/`: `DocTypeRulesRecord.cs`, `IRulesDatabaseProvider.cs`, `PersistenceConstants.cs`
- Create in `src/code/DTR.Infrastructure/Persistence/`: `DocTypeRulesDbContext.cs`, `RulesDatabaseProviderSelector.cs`, `RulesMigrationHandler.cs`; `src/code/DTR.Infrastructure/InfrastructureComposer.cs`, `Extensions/UmbracoBuilderExtensions.cs`
- Create in each of `DTR.Persistence.Sqlite` and `DTR.Persistence.SqlServer`: `<Provider>RulesDatabaseProvider.cs`, `<Provider>PersistenceComposer.cs`, `DesignTimeDbContextFactory.cs`, `Migrations/` (generated)
- Create: `.config/dotnet-tools.json`, `scripts/add-migration.ps1`, `scripts/check-pending-model-changes.ps1`
- Create: `src/test/DTR.Infrastructure.Tests/` (project), `src/test/DTR.Integration.Tests/Persistence/RulesDatabaseFixture.cs`, `SqlServerTestDatabase.cs`, `MigrationTests.cs`
- Modify: `src/Directory.Packages.props`, the csproj files above, `src/.editorconfig` (generated-code section for `Migrations`), `src/Umbraco.Community.DocTypeRules.slnx`, `.github/workflows/build-and-test.yml`

Copy and adapt from the reference: `ref:src/code/PNFT.Infrastructure/Tracking/PageNotFoundTrackerDbContext.cs`, `ref:src/code/PNFT.Persistence.Sqlite/*`, `ref:src/code/PNFT.Persistence.SqlServer/*`, `ref:scripts/*.ps1`, `ref:.config/dotnet-tools.json`, `ref:src/test/PNFT.Integration.Tests/Tracking/TrackingDatabaseFixture.cs` and `SqlServerTestDatabase.cs`, and the `mssql` service block of `ref:.github/workflows/pr-validation.yml`.

**Interfaces:**
- Produces:
  - `public sealed class DocTypeRulesRecord { int Id; Guid DocumentTypeKey; int SchemaVersion; string Rules; DateTime Updated; }` (`Updated` is UTC).
  - `PersistenceConstants.TableName = "docTypeRules"`, `MigrationsHistoryTable = "__docTypeRulesMigrations"`.
  - `public interface IRulesDatabaseProvider { string ProviderName { get; } void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString); }`
  - `public class DocTypeRulesDbContext : DbContext` with `DbSet<DocTypeRulesRecord> Records`; unique index on `DocumentTypeKey`; `Rules` required with no maximum length.
  - `IDbContextFactory<DocTypeRulesDbContext>` in the container (through `AddUmbracoDbContext`, the non-obsolete overload that Umbraco 17.0.0 has).
  - Test base `RulesDatabaseFixture(RulesDatabase database)` with `CreateContext()`, `CreateEmptyDatabaseAsync()`, `GetTableNamesAsync(...)`, run once per database through `[TestFixtureSource]`.
  - Environment variables `DTR_SQLSERVER_CONNECTION` and `DTR_REQUIRE_SQLSERVER`.

- [ ] **Step 1: Add packages and projects.** `Umbraco.Cms.Persistence.EFCore` (same range as the other Umbraco packages) referenced by Core and the entry project; `Microsoft.EntityFrameworkCore.Design` in both provider projects with `PrivateAssets=all`, at the EF Core version the lock file resolves; `dotnet-ef` at that same version in `.config/dotnet-tools.json`. Add `Infrastructure.Tests` to the solution.

- [ ] **Step 2: Write the failing tests.**
  - `Infrastructure.Tests/ProviderRegistrationTests`: each provider reports its name (`Microsoft.Data.Sqlite`, `Microsoft.Data.SqlClient`), its own assembly as migrations assembly and `__docTypeRulesMigrations` as history table; the selector returns the provider for a name case-insensitively and `null` for an unknown name.
  - `Infrastructure.Tests/RulesMigrationHandlerTests`: migrates at `RuntimeLevel.Run`; does nothing below it; logs and does not throw when no provider matches or the migration throws.
  - `Integration.Tests/Persistence/MigrationTests : RulesDatabaseFixture`: after `MigrateAsync` the table `docTypeRules` exists; a second row with the same `DocumentTypeKey` throws `DbUpdateException`; a 100,000-character `Rules` value round-trips.

- [ ] **Step 3: Run them.** `dotnet test src/` → FAIL (types missing).

- [ ] **Step 4: Implement** the record, context, providers, selector, composers and the handler `RulesMigrationHandler : INotificationAsyncHandler<UmbracoApplicationStartingNotification>` (test seam for the migrate call as in the reference's `TrackingMigrationService`).

- [ ] **Step 5: Create the first migration.** `pwsh scripts/add-migration.ps1 -Name InitialCreate`; then `pwsh scripts/check-pending-model-changes.ps1` → no pending changes.

- [ ] **Step 6: Run the tests.** SQLite: PASS. SQL Server: set `DTR_SQLSERVER_CONNECTION` to a local instance if one is available and run again; otherwise the cases are ignored locally and CI is the proof.

- [ ] **Step 7: CI.** In the `build` job of `build-and-test.yml` add the `mssql` service, the two environment variables on the Test step (`DTR_REQUIRE_SQLSERVER: 'true'`) and a "Check pending model changes" step after Build. Add the two new bundled files, if any, to `check-package.ps1`.

- [ ] **Step 8: Start the test site** and confirm in its log that the migration ran and the table exists (`sqlite3` or a second start that reports no pending migration).

- [ ] **Step 9: Commit** (`feat(infrastructure): add rules table with SQLite and SQL Server migrations`).

---

### Task 2: Rules document, store and cache

**Files:**
- Create in `src/code/DTR.Core/Rules/`: `DocTypeRuleSet.cs`, `DocumentRules.cs`, `PropertyRules.cs`, `ContainerRules.cs`, `IDocTypeRulesStore.cs`
- Create in `src/code/DTR.Infrastructure/Rules/`: `RuleSetSerializer.cs`, `DocTypeRulesStore.cs`, `DocTypeRulesCacheRefresher.cs` (with its notification and payload)
- Test: `Infrastructure.Tests/Rules/RuleSetSerializerTests.cs`, `Integration.Tests/Rules/DocTypeRulesStoreTests.cs`, `Infrastructure.Tests/Rules/DocTypeRulesCacheRefresherTests.cs`

**Interfaces:**
- Consumes: `IDbContextFactory<DocTypeRulesDbContext>`, `DocTypeRulesRecord`, `RulesDatabaseFixture`.
- Produces:
  - `DocTypeRuleSet { int SchemaVersion; DocumentRules Document; Dictionary<Guid, PropertyRules> Properties; Dictionary<Guid, ContainerRules> Containers; }`. `DocTypeRuleSet.CurrentSchemaVersion = 1`. The three section classes are empty apart from `[JsonExtensionData] Dictionary<string, JsonElement>? Extra`; `DocTypeRuleSet` has the same member. Feature specs add typed members to the section classes.
  - `bool DocTypeRuleSet.IsEmpty` : true when no section holds any data, known or unknown.
  - JSON shape: `{ "schemaVersion": 1, "document": {}, "properties": { "<guid>": {} }, "containers": { "<guid>": {} } }`, camelCase.
  - `internal interface IDocTypeRulesStore { Task<DocTypeRuleSet?> GetAsync(Guid documentTypeKey, CancellationToken ct); Task<IReadOnlyDictionary<Guid, DocTypeRuleSet>> GetManyAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct); Task SaveAsync(Guid documentTypeKey, DocTypeRuleSet rules, CancellationToken ct); Task DeleteAsync(Guid documentTypeKey, CancellationToken ct); }`
  - `DocTypeRulesCacheRefresher.UniqueId` (a new GUID), payload `record DocTypeRulesCachePayload(Guid DocumentTypeKey)`.

- [ ] **Step 1: Write the failing serializer tests.** Round trip of an empty set; unknown top-level member, unknown member inside `document`, and unknown member inside one property section all survive deserialize → serialize unchanged; a malformed JSON string yields an empty set and a logged warning, not an exception; `IsEmpty` is false when only an unknown member is present.

- [ ] **Step 2: Write the failing store tests** (`: RulesDatabaseFixture`, both databases).
  - `GetAsync` returns `null` when there is no row.
  - `SaveAsync` then `GetAsync` returns the set, `Updated` within a minute of now, kind UTC.
  - `SaveAsync` twice keeps one row.
  - Saving an empty set deletes the row.
  - Two `SaveAsync` calls for the same new key started together both complete and leave one row (Review Focus 2).
  - `GetManyAsync` with 2,500 keys returns without error on SQL Server (parameter limit) and returns only existing ones.
  - `GetAsync` twice hits the database once; after `SaveAsync` or `DeleteAsync` the next `GetAsync` reads again.

- [ ] **Step 3: Write the failing refresher test.** `RefreshInternal` with a payload removes that key from the store's cache and leaves others.

- [ ] **Step 4: Run.** FAIL.

- [ ] **Step 5: Implement.** Upsert as in `ref:src/code/PNFT.Infrastructure/Blocking/BlockRuleService.cs` (`ExecuteUpdateAsync`, insert, on unique violation update again). Cache in `AppCaches.RuntimeCache` under `DocTypeRules.<key>`, caching "no row" too. After a committed write call `DistributedCache.RefreshByPayload(UniqueId, [payload])`. `GetManyAsync` batches database reads in groups of 1,000 keys.

- [ ] **Step 6: Run.** PASS on SQLite (and SQL Server when configured).

- [ ] **Step 7: Commit** (`feat(infrastructure): add rules document, store and cache refresher`).

---

### Task 3: Service: validation, effective rules, pruning

**Files:**
- Create in `src/code/DTR.Core/Rules/`: `IDocTypeRulesService.cs`, `SaveRulesResult.cs` (status enum + warnings), `RuleWarning.cs`, `EffectiveRules.cs`
- Create in `src/code/DTR.Infrastructure/Rules/`: `DocTypeRulesService.cs`, `ContentTypeDeletedHandler.cs`, `ContentTypeSavedHandler.cs`
- Test: `Infrastructure.Tests/Rules/DocTypeRulesServiceTests.cs` (mocked `IContentTypeService` and store), `Integration.Tests/Rules/ContentTypeNotificationTests.cs` (`UmbracoIntegrationTest`)

**Interfaces:**
- Consumes: `IDocTypeRulesStore`, `DocTypeRuleSet`.
- Produces:
  - `enum SaveRulesStatus { Saved, DocumentTypeNotFound, Invalid }`; `record SaveRulesResult(SaveRulesStatus Status, IReadOnlyList<string> Errors, IReadOnlyList<RuleWarning> Warnings)`.
  - `record RuleWarning(string Code, string Message, Guid? PropertyKey)`. No code is produced yet; feature specs add them.
  - `record EffectiveRules(Guid DocumentTypeKey, DocumentRules Document, IReadOnlyDictionary<Guid, PropertyRules> Properties, IReadOnlyDictionary<Guid, ContainerRules> Containers)`.
  - `internal interface IDocTypeRulesService`:
    - `Task<(DocTypeRuleSet Rules, IReadOnlyList<RuleWarning> Warnings)?> GetAsync(Guid documentTypeKey, CancellationToken ct)` : `null` when the document type does not exist; an empty set when it exists without a row.
    - `Task<SaveRulesResult> SaveAsync(Guid documentTypeKey, DocTypeRuleSet rules, CancellationToken ct)`
    - `Task<IReadOnlyList<EffectiveRules>> GetEffectiveAsync(IReadOnlyCollection<Guid> documentTypeKeys, IReadOnlyCollection<string> userGroupAliases, CancellationToken ct)` : unknown keys are left out of the result.

- [ ] **Step 1: Write the failing unit tests.**
  - Save: unknown document type → `DocumentTypeNotFound`, store not called. A property key that is not one of the type's own property types → `Invalid` with an error naming the key. A container key that is not one of the type's own groups → `Invalid`. A property key that belongs to a composition, not to the type itself → `Invalid`. An element type with a non-empty `document` section → `Invalid`. Valid set → `Saved` and the store receives it with `SchemaVersion = 1`.
  - Effective: a type with no compositions returns its own three sections. A type with two compositions returns its own `document` and `containers` and the union of all three types' `properties`; the compositions' `document` sections are not included. A composition of a composition is included. An unknown key is skipped. Twelve keys in one call read the store once (`GetManyAsync`).
- [ ] **Step 2: Write the failing integration tests** (real Umbraco, SQLite).
  - Deleting a document type removes its row; deleting a parent folder's child types removes theirs.
  - Saving a document type after removing a property removes that property's section and keeps the others.
  - Saving after removing a group removes that container's section.
  - Switching a type to element type empties its `document` section and keeps `properties`.
  - A save that changes nothing relevant does not write (assert `Updated` unchanged).
- [ ] **Step 3: Run.** FAIL.
- [ ] **Step 4: Implement.** Register the two handlers with `AddNotificationAsyncHandler`. Compositions come from `IContentTypeComposition.CompositionKeys()`. The integration test base needs the package composers run and `LocalServerMessenger` for cache refreshes, as `PackageBootTests` and `ref:src/test/PNFT.Integration.Tests/LocalServerMessenger.cs` show; move the composer-running code of `PackageBootTests` into a shared base class.
- [ ] **Step 5: Run.** PASS.
- [ ] **Step 6: Commit** (`feat(infrastructure): add rules service with validation, effective rules and pruning`).

---

### Task 4: Management API

**Files:**
- Create in `src/code/DTR.BackOffice/`: `Controllers/DocTypeRulesControllerBase.cs`, `Controllers/GetRulesController.cs`, `Controllers/UpdateRulesController.cs`, `Controllers/GetEffectiveRulesController.cs`, `Models/*.cs`, `Configuration/DocTypeRulesOperationIdHandler.cs`
- Modify: `BackOfficeComposer.cs`, `DTR.Core/DocTypeRulesConstants.cs` (`ApiRoute = "doctyperules/api/v{version:apiVersion}"`)
- Test: `Integration.Tests/ManagementApi/RulesApiTests.cs`, `EffectiveRulesApiTests.cs`

Copy the controller, model and test conventions from `ref:src/code/PNFT.BackOffice/Controllers/TrackedUrlsControllerBase.cs`, `UpdateBlockRuleController.cs`, `Configuration/TrackedUrlsOperationIdHandler.cs` and `ref:src/test/PNFT.Integration.Tests/ManagementApi/BlockRulesApiTests.cs` (including the csproj additions that test needs and `AuthenticateInNewGroupAsync` from `TrackedUrlsApiTests.cs`).

**Interfaces:**
- Consumes: `IDocTypeRulesService`.
- Produces (URLs under `/umbraco/doctyperules/api/v1`; operation id = action name, which becomes the TypeScript function name):
  - `GET /document-type/{key:guid}` → `getRules` → 200 `RulesResponseModel { rules: RuleSetModel, warnings: RuleWarningModel[] }`, 404. Policy `AuthorizationPolicies.TreeAccessDocumentTypes`.
  - `PUT /document-type/{key:guid}` body `UpdateRulesRequestModel { rules: RuleSetModel }` → `updateRules` → 200 `RulesResponseModel`, 400 `ProblemDetails` (errors joined in `detail`), 404. Same policy.
  - `GET /effective?key=<guid>&key=<guid>` → `getEffectiveRules` → 200 `EffectiveRulesResponseModel { items: EffectiveRulesModel[] }`. Policy `AuthorizationPolicies.SectionAccessContent`. More than 40 keys (URL length on a default IIS) → 400.
  - `RuleSetModel` mirrors `DocTypeRuleSet` (`schemaVersion`, `document`, `properties`, `containers`) and keeps unknown members.

- [ ] **Step 1: Write the failing tests.**
  - Rules: anonymous → 401. User with only the Content section → 403 on GET and PUT. Settings user: GET for an unknown key → 404; GET for a type without rules → 200 with an empty set; PUT for an unknown key → 404 and no row (Review Focus 1); PUT with a foreign property key → 400 with a non-empty `detail`; PUT then GET returns what was sent, including an unknown member inside `document` (Review Focus 3).
  - Effective: anonymous → 401. User with only the Settings section → 403. Content user: one key; two keys; an unknown key is left out; a type with a composition returns the composition's property sections; 201 keys → 400.
- [ ] **Step 2: Run.** FAIL (404 for every route).
- [ ] **Step 3: Implement.** The controller for effective rules reads the group aliases from `IBackOfficeSecurityAccessor.BackOfficeSecurity?.CurrentUser?.Groups`.
- [ ] **Step 4: Run.** PASS. Start the test site and open `/umbraco/swagger/doctype-rules/swagger.json`: three operations named `getRules`, `updateRules`, `getEffectiveRules`.
- [ ] **Step 5: Commit** (`feat(api): add rules and effective-rules endpoints`).

---

### Task 5: Client plumbing: generated API client and localization

**Files (all under `src/code/DTR.BackOffice.Client/`):**
- Create: `openapi-ts.config.ts`, `src/api/*` (generated, committed), `src/client-ready.ts`, `src/localization/manifests.ts`, `src/localization/en.ts`, `src/rules/rules.api.ts`, `src/rules/rules.api.test.ts`, `src/rules/types.ts`
- Modify: `package.json` (`@hey-api/openapi-ts`, script `generate-client`), `src/entry.ts`, `src/entry.test.ts`, `src/manifests.ts`

Copy from `ref:src/code/PNFT.BackOffice.Client/openapi-ts.config.ts`, `src/entry.ts`, `src/client-ready.ts`, `src/localization/*`, and the pure-service pattern of `src/blocking/block-rule.service.ts` with its test.

**Interfaces:**
- Consumes: the three operations of Task 4.
- Produces:
  - `type RuleSet = { schemaVersion: number; document: Record<string, unknown>; properties: Record<string, Record<string, unknown>>; containers: Record<string, Record<string, unknown>> }` and `emptyRuleSet(): RuleSet`.
  - `type LoadResult = { kind: 'loaded'; rules: RuleSet; warnings: RuleWarning[] } | { kind: 'notFound' } | { kind: 'error'; message: string }`.
  - `type SaveResult = { kind: 'saved'; rules: RuleSet; warnings: RuleWarning[] } | { kind: 'invalid'; message: string } | { kind: 'notFound' } | { kind: 'error'; message: string }`.
  - `loadRules(send, unique): Promise<LoadResult>`, `saveRules(send, unique, rules): Promise<SaveResult>`, `loadEffectiveRules(send, uniques): Promise<EffectiveRules[] | undefined>`. `send` is a function that performs the generated call, so these functions import nothing from the backoffice and never throw.
  - Localization keys under `docTypeRules_`: `rulesTab` ("Rules"), `propertyRulesTab` ("Rules"), `noRules` ("No rules are available yet."), `saveFailed` ("The document type was saved, but its rules were not. Save again to retry."), `saveInvalid` ("The rules were not saved: {0}").

- [ ] **Step 1: Generate the client** with the test site running (`npm run generate-client`), commit `src/api`.
- [ ] **Step 2: Write the failing tests** for `rules.api.ts`: status 200, 400 (message from `problemDetails.detail`), 404 and a network error each map to the result kinds above; `send` receives the unique and the body.
- [ ] **Step 3: Run** `npm test` → FAIL.
- [ ] **Step 4: Implement**; configure the generated client in `entry.ts` from `UMB_AUTH_CONTEXT`; register the localization manifest. Extend `entry.test.ts` for the auth-context wiring.
- [ ] **Step 5: Run** `npm test` and `npm run build` → PASS. Run `check-package.ps1` on a fresh pack → still no `localhost` in the bundle.
- [ ] **Step 6: Commit** (`feat(client): add generated API client and localization`).

---

### Task 6: Rules workspace context: draft, save triggers, guard

**Files (under `src/code/DTR.BackOffice.Client/src/rules/`):**
- Create: `rules-draft.ts`, `rules-draft.test.ts` (pure state), `rules-workspace.context.ts`, `rules-workspace.context-token.ts`, `rules-save-coordinator.ts`, `rules-save-coordinator.test.ts`, `unsaved-rules-guard.ts`, `unsaved-rules-guard.test.ts`, `manifests.ts`

Split so the logic is testable without the backoffice: `RulesDraft` (state), `RulesSaveCoordinator` (when to save, given callbacks), `UnsavedRulesGuard` (navigation), and a thin context class that wires them to Umbraco.

**Interfaces:**
- Consumes: `loadRules`, `saveRules`, `RuleSet`.
- Produces:
  - `class RulesDraft`: `load(rules)`, `get(): RuleSet`, `getDocument()`, `setDocument(partial)`, `getProperty(unique)`, `setProperty(unique, alias, partial)`, `getContainer(unique)`, `setContainer(unique, partial)`, `isDirty(): boolean`, `markSaved(rules)`, `rekey(properties: { unique: string; alias: string }[], containerUniques: string[])`. Setting a section to an object with no members removes the section. `isDirty` compares canonical JSON (sorted keys) with what was loaded.
  - `class RulesSaveCoordinator` constructed with `{ save(unique, rules): Promise<SaveResult>; notifyFailure(message); getStructure(): { properties; containerUniques } }`; methods `onCreated(unique)`, `onUpdated(unique)`. It re-keys, saves when the draft is dirty, marks saved on success, and on `invalid`, `notFound` or `error` keeps the draft dirty and calls `notifyFailure`. A second trigger while a save is running waits and then saves again if still dirty.
  - `UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT`: token with alias `'DocTypeRules.WorkspaceContext'`, giving the draft accessors above plus observables `document`, `warnings`, `isElement`.
  - Manifest `DocTypeRules.WorkspaceContext.DocumentType` (`workspaceContext`, condition `Umb.Condition.WorkspaceAlias` = `Umb.Workspace.DocumentType`).

- [ ] **Step 1: Write the failing draft tests.** Fresh draft is clean. Setting then reverting a value is clean again. An unknown member loaded from the server is still there after `setDocument` and after `markSaved` (Review Focus 3). `rekey`: a section whose unique is still present stays; one whose unique is gone but whose alias matches a present property moves to that property's unique; one with neither is dropped; container sections for missing uniques are dropped.
- [ ] **Step 2: Write the failing coordinator tests.**
  - Created with a clean draft → no save. Created with a dirty draft → one save with the new unique.
  - Updated for another unique → no save. Updated, dirty → one save; clean → none.
  - No trigger at all (the rejected create or update case) → no save.
  - Save answers `error` → `notifyFailure` called once, draft still dirty; the next `onUpdated` saves again and succeeds (Review Focus 4).
  - Save answers `notFound` → failure notified, draft dirty.
  - Two `onUpdated` in quick succession → saves do not overlap.
- [ ] **Step 3: Write the failing guard tests.** With a clean draft the event is not prevented. With a dirty draft and Umbraco reporting no changes of its own, the event is prevented and the modal opens once; confirming navigates on, cancelling stays and keeps the draft. With Umbraco reporting its own unsaved changes the guard does nothing (Review Focus 5). A URL inside the workspace's own path is not guarded. After `destroy` the listener is gone.
- [ ] **Step 4: Run** `npm test` → FAIL.
- [ ] **Step 5: Implement.** In the context: consume `UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT`; load when `unique` is set and `isNew` is false; reset the draft when `unique` changes; call `onCreated` when `isNew` goes from `true` to `false`; listen for `UmbEntityUpdatedEvent` on `UMB_ACTION_EVENT_CONTEXT` and call `onUpdated` when entity type and unique match; raise failures through `UMB_NOTIFICATION_CONTEXT` (`danger`) with the localized texts. The guard listens for `willchangestate` on `window`, asks `workspaceContext.getHasUnpersistedChanges()`, compares the URL with `workspaceContext.routes.getActiveLocalPath()` and opens `UMB_DISCARD_CHANGES_MODAL`.
- [ ] **Step 6: Run** `npm test`, `npm run build` → PASS.
- [ ] **Step 7: Commit** (`feat(client): add rules workspace context with save-after-save and unsaved guard`).

---

### Task 7: The two rules views and their extension types

**Files (under `src/code/DTR.BackOffice.Client/src/`):**
- Create: `rules/views/document-rules-view.element.ts`, `rules/views/property-rules-view.element.ts`, `rules/conditions/not-element-type.condition.ts`, `rules/conditions/in-document-type.condition.ts`, `rules/extension-types.ts`, tests next to each, update `rules/manifests.ts`

**Interfaces:**
- Consumes: `UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT`.
- Produces:
  - Extension types `docTypeRulesDocumentEditor` and `docTypeRulesPropertyEditor`: `{ type, alias, name, weight?, element, conditions? }`. Declared in the global `UmbExtensionManifestMap`.
  - `workspaceView` `DocTypeRules.WorkspaceView.DocumentType.Rules`: label `#docTypeRules_rulesTab`, pathname `rules`, icon `icon-traffic`, weight 500 (after Settings), conditions: workspace alias `Umb.Workspace.DocumentType` and `DocTypeRules.Condition.NotElementType`.
  - `workspaceView` `DocTypeRules.WorkspaceView.PropertyType.Rules`: label `#docTypeRules_propertyRulesTab`, pathname `rules`, weight 500, conditions: workspace alias `Umb.Workspace.PropertyType` and `DocTypeRules.Condition.InDocumentType` (true only when a document type workspace surrounds it, so media and member types are excluded).
  - The property view sets the attribute and property `propertyUnique` and `propertyAlias` on each registered element; elements read and write through the context with those.
  - Both views render `umb-extension-slot` for their type and the text `#docTypeRules_noRules` when no extension is registered.

- [ ] **Step 1: Write the failing tests.** The two conditions: permitted follows `isElement === false`; not permitted when no document type workspace context answers. Manifest test: the four manifests exist with the aliases, pathnames and conditions above. View tests (rendering in happy-dom or the reference's element-test setup, whichever the client project already supports; if neither, test the views' pure helper that derives `{ propertyUnique, propertyAlias }` from the property workspace data and cover rendering in Task 9's E2E).
- [ ] **Step 2: Run.** FAIL.
- [ ] **Step 3: Implement.** The property view reaches the surrounding document type workspace's rules context with `passContextAliasMatches()` (the property workspace is itself a workspace and would otherwise answer first). It reads `unique` and `data.alias` from `UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT`.
- [ ] **Step 4: Run** tests and build → PASS. In the test site: a document type shows a "Rules" tab with the empty text; an element type does not; a property's settings sidebar shows a second tab "Rules"; a media type's property does not.
- [ ] **Step 5: Commit** (`feat(client): add rules views and extension types for feature controls`).

---

### Task 8: Effective rules in the document workspace

**Files (under `src/code/DTR.BackOffice.Client/src/effective/`):**
- Create: `effective-rules.context.ts`, `effective-rules.context-token.ts`, `effective-rules-loader.ts`, `effective-rules-loader.test.ts`, `manifests.ts`

**Interfaces:**
- Consumes: `loadEffectiveRules`.
- Produces:
  - `class EffectiveRulesLoader` with `load(uniques: string[]): Promise<void>` and `get(unique): EffectiveRules | undefined`; it requests only uniques it does not have, in one call, and drops everything on `reset()`.
  - `UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT` (alias `'DocTypeRules.EffectiveRulesContext'`): observable `rules` (effective rules of the document's type, `undefined` while loading), `forContentType(unique)` for element types, and `onApply(callback)`: callbacks run each time rules were loaded or the workspace reset its state, which is when feature code must re-add its guard rules.
  - Manifest `DocTypeRules.WorkspaceContext.Document` (`workspaceContext` on `Umb.Workspace.Document`).

- [ ] **Step 1: Write the failing loader tests.** One call for several uniques; no call for uniques already loaded; after `reset` they are requested again; a failed call leaves the entry undefined and a later `load` retries.
- [ ] **Step 2: Run.** FAIL.
- [ ] **Step 3: Implement.** The context observes `contentTypeUnique` and `unique` on `UMB_DOCUMENT_WORKSPACE_CONTEXT`; a change of either resets, reloads and runs the `onApply` callbacks.
- [ ] **Step 4: Run** tests and build → PASS.
- [ ] **Step 5: Commit** (`feat(client): add effective rules context for the document workspace`).

---

### Task 9: Marker extension in the test site and E2E tests

**Files:**
- Create: `test-sites/Website-V17/App_Plugins/DocTypeRulesE2E/umbraco-package.json`, `marker.js` (plain JavaScript, no build): one `docTypeRulesDocumentEditor` and one `docTypeRulesPropertyEditor` that each render a text input bound to the member `e2eMarker` of their section, plus a `workspaceContext` on `Umb.Workspace.Document` that writes the loaded effective rules as JSON into a hidden element with `data-mark="dtr-e2e-effective"`.
- Create: `src/test/DTR.E2E/tests/rules-save.spec.ts`, `tests/helpers.ts`
- Modify: `test-sites/Website-V17/Website-V17.csproj` if `App_Plugins` needs including; `check-package.ps1` test to assert the marker is not in the package.

The marker is an unknown member to the server, so these tests also prove that unknown members survive the whole path.

**Interfaces:**
- Consumes: everything above, through the browser only.

- [ ] **Step 1: Write the tests** (each creates its own document type with a unique name through `umbracoApi` from `@umbraco/playwright-testhelpers` and deletes it afterwards; rules are read back through the package's API with the logged-in session):
  1. **Create:** new document type, type a marker in the Rules tab, Save → API returns the marker for the new type.
  2. **Update:** open it, change the marker, Save → API returns the new value; reload the page → the input shows it.
  3. **Rules-only update with Ctrl+S** → saved.
  4. **Property rule:** add a property, set a marker in its Rules tab, submit the sidebar, Save → API returns the marker under that property's key.
  5. **Removed property:** delete the property, Save → its section is gone.
  6. **Rejected create** (alias of an existing type): Save → no rules row for the new unique (API 404) (Review Focus 1).
  7. **Rejected update** (change the alias to an existing one and change the marker): Save → API still returns the old marker; fix the alias, Save → new marker.
  8. **Failed rules save:** route the package's PUT to answer 500 once; Save → the error notification is shown and the document type is saved; Save again → API returns the marker (Review Focus 4).
  9. **Leave with unsaved rules:** change the marker, click another tree item → one discard dialog; "stay" keeps the value; "discard" leaves and the API has the old value (Review Focus 5).
  10. **Element type:** create an element type → no Rules tab.
  11. **Effective rules:** a document type with a composition that has a property marker; open a document of that type → the hidden element contains the composition's property marker.
- [ ] **Step 2: Run** against the test site → every failure is investigated with superpowers:systematic-debugging; a test is only changed when it asserted something the spec does not say.
- [ ] **Step 3: Run the whole suite three times** → no flaky test.
- [ ] **Step 4: Commit** (`test(e2e): cover the rules save path with a test-site marker extension`).

---

### Task 10: Documentation, verification, pull request

**Files:** `README.md`, `CONTRIBUTING.md`, `CLAUDE.md`, `docs/extending.md` (new: how a feature adds a rule: fields on the section classes, validation, an editor extension, enforcement; the two extension types and the two context tokens)

- [ ] **Step 1: Write the docs.** CONTRIBUTING gains: migrations (`scripts/add-migration.ps1`, the pending-changes check), SQL Server tests (the two environment variables), regenerating the API client, the marker extension. CLAUDE.md: new layout, commands, "things that bite" found on the way, and remove the "Deferred to spec 2" list.
- [ ] **Step 2: Fresh verification** from a cleaned tree: client `npm ci`, `npm test`, `npm run build`; `dotnet build src/ -c Release -warnaserror`; `dotnet test src/ -c Release`; `scripts/check-pending-model-changes.ps1`; pack and `check-package.ps1`; test site on an empty database; E2E.
- [ ] **Step 3: Commit** (`docs: describe the foundation and how features extend it`).
- [ ] **Step 4:** Final whole-branch review, then push and open the pull request named in Global Constraints; confirm `PR validation` passes, including the SQL Server tests.

---

## Not in this plan

- Any rule a user can set (specs 3 to 8), block support for the property views (specs 6 to 8), uSync, Deploy and MCP (specs 9 to 11).
- Group resolution logic (spec 6).
- Umbraco 18 and 19.
