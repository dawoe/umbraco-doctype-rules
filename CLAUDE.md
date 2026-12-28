# Doctype Rules

An Umbraco package (`Umbraco.Community.DocTypeRules`) that adds editor guardrails to document types: prevent unpublish/delete, hide preview/links, creation restrictions, hide and read-only per user group, conditional display and conditional mandatory. `main` targets Umbraco 17 on .NET 10.

Status: the solution, pipeline and release process (spec 1) and the foundation (spec 2) are built: rule storage with migrations for SQLite and SQL Server, a cached rules store, a validating service that cleans up when document types change, the Management API, saving rules with the document type, the two Rules tabs with their extension types, and the effective rules context in the content editor. The first rule is built (spec 3): Prevent unpublish and Prevent delete, with their switches, server refusals and hidden menu actions. The second rule is built (spec 4): Hide preview button and Hide links, backoffice only, a tidy-screen feature and not access control. The third rule is built (spec 5): creation restrictions (once in CMS, under the parent, or under an ancestor), with a content type filter and notification handlers on the server. The groundwork for the property rules is built (spec 5a): effective rules for blocks, one class that puts rules on Umbraco's property guards, rule warnings and controls for element types. The fourth rule is built (spec 6): hide and read-only per user group, for properties, tabs and groups, on pages and in blocks, a tidy-screen feature and not access control. The fifth rule is built (spec 7): conditional display, "Show only when" on a property, on pages and in blocks, backoffice only, a tidy-screen feature and not access control. Next: spec 8 (conditional mandatory), which reuses the conditions of spec 7.

## Where things are

- `src/Umbraco.Community.DocTypeRules.slnx`: the solution.
- `src/code/Umbraco.Community.DocTypeRules`: entry project and the only packed one; bundles the assemblies of the other projects and the client bundle as static web assets.
- `src/code/*.Core` (shared constants and contracts), `*.Infrastructure` (`DocTypeRulesDbContext`, provider selection, migration at startup), `*.Persistence.Sqlite` and `*.Persistence.SqlServer` (provider and migrations per database), `*.BackOffice` (composer, Management API under `/umbraco/doctyperules/api/v1`, OpenAPI document `doctype-rules`). `Protection` in `*.Core` (the decision and messages) and `*.Infrastructure` (queries, protected types, notification handler) enforces the protection rules. `Creation` in the same two projects (decision, messages, provider, count query, filter, notification handler) enforces the creation restrictions; `Creation` in `*.BackOffice` tells them which page the current request moves. `Rules` in `*.Core` has the effective rules (`EffectiveRules`, `EffectivePropertyRules`, `EffectiveContainerRules`), what cannot be hidden (`HideEligibility`), the member names that are never stored (`EffectiveOnlyMembers`) and the two extension points of `DocTypeRulesService`: `IEffectiveRulesContributor` and `IRuleWarningProvider`; the rules per user group implement both. `Groups` in `*.Core` (`GroupAliases`) and `*.Infrastructure` (contributor and warning provider) has the server part of hide and read-only per user group; `GET /user-groups` is in `*.BackOffice`. `Conditions` in `*.Core` has the kinds of triggers (`TriggerKinds`), whether a condition can be used (`ConditionCheck`), the evaluator (`ConditionEvaluator`, not called by the server yet; for spec 8) and the search for circles (`ShowWhenCycles`); `Conditions` in `*.Infrastructure` has the contributor and the warning provider of conditional display (`ShowWhenContributor`, `ShowWhenWarningProvider`). `RuleCondition` and `ConditionComparison` are in `Rules`.
- `src/code/*.BackOffice.Client`: Vite + Lit + Vitest. Entry `src/entry.ts` registers `src/manifests.ts`. `src/api` is the generated API client, never edited by hand; `src/rules/rules.requests.ts` calls it through Umbraco's `umbHttpClient` and `rules.api.ts` maps the answers to result types. `src/rules/rules-workspace.context.ts` connects `RulesDraft`, `RulesSaveCoordinator` and `UnsavedRulesGuard` to the document type workspace; `src/rules/views` holds the two Rules tabs, `src/rules/extension-types.ts` the types a control is registered with (`docTypeRulesDocumentEditor`, `docTypeRulesPropertyEditor`), `src/rules/conditions` when the tabs are shown, `src/rules/can-hide.ts` the client's copy of `HideEligibility`, `src/rules/property-key-references.ts` the list of rules that store the key of another property. `src/effective` holds the context on the document workspace that offers features the effective rules (`EffectiveRulesLoader`, `CurrentDocumentRules`), the same for a block (`block-rules.context.ts`), what both hand to a feature (`EffectiveRulesTarget` with its `PropertyRuleApplier`) and the workaround for Umbraco's property list of a block (`BlockPropertyListHold`). `src/protection` holds the protection switches, the condition that hides Umbraco's actions and the global context that tells it which document types are protected (`GET /protected-types`). `src/groups` holds hide and read-only per user group: the context for the page and for a block, the user group picker and the controls of the two Rules tabs. `src/display` holds the switches for Hide preview button and Hide links and the condition `DocTypeRules.Condition.NotHiddenByRules`, appended to Umbraco's Save and preview action and Links info app, which waits for the effective rules of the open page. `src/creation` holds the Creation box of the Rules tab. `src/conditions` holds the client's copy of `TriggerKinds` and `ConditionEvaluator`. `src/show-when` holds conditional display: the "Show only when" box (`show-when-editor.element.ts`, its logic in `show-when-control.ts`) and the feature in the content editor (`ShowWhenFeature`, connected by the two contexts in `show-when.context.ts`). `src/localization` holds the English texts, `src/icons` the package icon `icon-doctype-rules` (the logo as a line icon) used by both Rules tabs. Output goes to `*.BackOffice/wwwroot/App_Plugins/DocTypeRules` (git-ignored).
- `src/test/*.BackOffice.Tests` and `*.Infrastructure.Tests` (NUnit + Moq), `*.Integration.Tests` (Umbraco integration tests on SQLite; persistence tests on SQLite and SQL Server), `*.E2E` (Playwright with `@umbraco/playwright-testhelpers`; `tests/helpers.ts` has the shared `test` fixture and API requests; `tests/protection.spec.ts` covers the protection rules, `tests/display.spec.ts` the hide rules, `tests/creation.spec.ts` the creation restrictions, `tests/show-when.spec.ts` conditional display, `tests/property-rules.spec.ts` the groundwork for the property rules, `tests/block-guard.spec.ts` whether a property in a block follows Umbraco's view guard, `tests/group-rules.spec.ts` hide and read-only per user group with a second user; its `restricted` and `logInAs` fixtures make that user and a user group).
- `src/test/condition-cases.json`: the cases that the evaluators in C# and TypeScript both run.
- `test-sites/Website-V17`: Umbraco 17 site on `https://localhost:44401`, profile `single-site`, unattended install, Clean starter kit for document types and content (its `Views` and `wwwroot` assets are committed). `App_Plugins/DocTypeRulesE2E` is test-only: the marker control (`marker.js`), a feature that hides properties through the applier (`hide-probe.js`) and one that uses the guard of a block directly (`block-guard-probe.js`). It never goes into the package (the package check enforces it). Its `DeleteTestUserController.cs` deletes the users the tests made, because Umbraco refuses to delete a user who has logged in; it is compiled into the test site only.
- `.github/workflows`: `build-and-test.yml` (reusable: jobs `build` and `e2e`), called by `pr-validation.yml`, `ci.yml` (prerelease to the MyGet feed `dawoe-umbraco`) and `release.yml` (stable to NuGet, tag, GitHub release).
- `scripts`: `add-migration.ps1` and `check-pending-model-changes.ps1`.
- `.github/scripts/check-package.ps1` and its tests: the list of files the package must contain (and the test-only files it must not). Add new assemblies there.
- `docs/extending.md`: how a feature or another package adds a rule; states what is public contract. Keep it in step with the extension types, the two contexts and the API.
- `docs/superpowers/specs`: overall design plus one spec per piece (01 to 14). `docs/superpowers/plans`: implementation plans.

## Commands

```
# client, in src/code/Umbraco.Community.DocTypeRules.BackOffice.Client
npm ci && npm test && npm run build
# regenerate src/api (committed) after the Management API changes; test site running
$env:NODE_TLS_REJECT_UNAUTHORIZED = '0'  # local self-signed certificate only
npm run generate-client

# server, in src
dotnet build
dotnet test
dotnet pack -c Release --output ../artifacts/nuget
pwsh ../.github/scripts/check-package.ps1 -PackageDirectory ../artifacts/nuget
pwsh ../.github/scripts/tests/check-package.tests.ps1

# migrations (repo root), after a model change
pwsh scripts/add-migration.ps1 -Name <MigrationName>
pwsh scripts/check-pending-model-changes.ps1

# SQL Server persistence tests (skipped without the connection; CI requires them)
$env:DTR_SQLSERVER_CONNECTION = 'Server=localhost;Integrated Security=true;TrustServerCertificate=True'
$env:DTR_REQUIRE_SQLSERVER = 'true'

# test site (repo root), then E2E in src/test/Umbraco.Community.DocTypeRules.E2E
dotnet run --project test-sites/Website-V17 --launch-profile single-site
npm ci && npx playwright install chromium
cp .env.example .env
npm run test:e2e
```

## Rules

- Check the Umbraco source in the local folders first (`C:\forks\Umbraco-CMS-release-17.4.2`, `-18.3.0`, `-19.0.0`) before decompiling or downloading anything.
- StyleCop and `src/.editorconfig` apply; every C# file starts with the licence header; the build must end with 0 warnings.
- Classes are `internal sealed` unless they must be public. Composers are internal too; Umbraco still finds them.
- EF Core for database code, with SQLite and SQL Server providers.
- Tests first: unit tests for server and client, Umbraco integration tests where possible, E2E for editor-facing behaviour.
- Rule configuration saves with the document type's Save button; no separate save buttons.
- Hide and read-only per user group is a tidy-screen feature, not access control. Say so wherever it is documented.
- Update README, docs, CONTRIBUTING.md and this file in the same change.
- Package versions are locked (`packages.lock.json`); after changing a package run `dotnet restore --force-evaluate` in `src`.
- A new manifest alias starts with `DocTypeRules.` (a client test enforces it).

## Things that bite

- The API controllers are `internal`; `DocTypeRulesControllerFeatureProvider` makes MVC find them, so a new one must derive from `DocTypeRulesControllerBase`.
- The API has its own models: a typed member added to a rules section class must also be added to its model and to `RuleModelMapper`, or a save through the API drops it.
- Umbraco's Management API makes every non-nullable property required in all OpenAPI documents, ours too. `OptionalRulesDocumentFilter` (in `ConfigureSwaggerOptions`) undoes that for members that are left out when off, in the models in its list; a new section model must be added there. `DocumentRulesModel`, `EffectivePropertyRulesModel` and `EffectiveContainerRulesModel` have such members; assert it for them as `RulesApiTests` does. `PropertyRulesModel` has `showWhen`, which `ShowWhenApiTests` asserts with the members of `EffectiveConditionModel`; `ContainerRulesModel` has none.
- The effective rules of properties and containers have their own classes and models: a typed member of `PropertyRules` or `ContainerRules` no longer passes through as an unknown member, and does not reach the content editor until a contributor copies it.
- An effective rules contributor must not change the stored sections (its context, and `effective.Document`): the document types of one request share them.
- The OpenAPI operation id is the action name in camel case; it becomes the function name in the generated client.
- `GET /effective` accepts at most 40 keys, so the query string (about 41 characters per key) stays under the 2048 characters IIS allows by default. A caller with more keys sends several requests.
- The 17.0.0 test package does not let `CustomMvcSetup` be overridden; API tests add the application part in `CustomTestSetup`.
- A typed member added to a rules section class (`DocumentRules`, `PropertyRules`, `ContainerRules`) must be added to its `IsEmpty`, or a set holding only that member is deleted instead of saved.
- Umbraco's runtime cache does not store null, and the integration test host disables caching and delivers no server messages; see `DocTypeRulesTestBase.CustomTestSetup`.
- Content type saved and deleted notifications are published after the commit; the handlers that clean up rules log failures and do not throw.
- `IContentTypeService.GetMany` with an empty list of keys returns every document type.
- Migrations run from a notification handler at runtime level `Run`; a failure is logged and the site keeps running.
- `AddUmbracoDbContext` uses the overload without `shareUmbracoConnection`: Umbraco 17.0.0 has no other.
- The root `.gitignore` has `*.e2e` (Visual Studio); a negation keeps the E2E project folder tracked. Keep it.
- `UmbracoIntegrationTest` discovers composers but does not run them, and does not start the runtime unless `Boot = true` (so no migrations run). Derive from `DocTypeRulesTestBase`, which does both.
- `NuGetAuditMode` is `direct`: the lock files pin Umbraco 17.0.0, whose transitive packages have advisories fixed in later 17.x releases.
- `version.json` switches off the version variables of Nerdbank.GitVersioning (`cloudBuild.setVersionVariables`): every project wrote them to the `GITHUB_ENV` file during a parallel build, and a torn line there failed the build step after a build that succeeded ("Unable to process file command 'env'", "Invalid format '7.0.0'"). No workflow reads them. A change to this setting does not reset the git height; a change to `version` does.
- `umbraco-package.json` carries a fixed version `17.0.0`; it is not stamped from the git version.
- Most `@umbraco-cms/backoffice` modules do not load in Vitest (no browser). Keep logic in plain classes and mock Umbraco's modules in a test of a context; `observable-api` does load.
- In a client context's `destroy`, call `super.destroy()` before destroying the states: it runs the `consumeContext` callbacks once more, and setting a destroyed state throws on Umbraco 17.4.
- The same document type can be open in two workspaces (a type that allows itself, opened from its Structure view), and both get every `UmbEntityUpdatedEvent`. Only the workspace's own event may save rules. That event comes before the rules are stored, so `RulesSavedEvent` tells the others when they are.
- After a save, `RulesDraft.rekey` drops a `showWhen` whose trigger is gone from the draft and the baseline, as the server does. Only for keys in its aliases: an unknown key can be a property of a composition, so `noteAliases` must get the properties of this document type only.
- After a create, Umbraco replaces the create URL with the edit URL; a navigation guard must let that through.
- Umbraco 17 adds a workspace view whose conditions turn true, but cannot remove one whose conditions turn false (`UmbWorkspaceEditorContext` destroys it and keeps it in its list): the tab stays dead, also after the conditions turn true again, and clicking it logs `provideAt is not a function`. So a workspace view condition must never be revoked: `DocTypeRules.Condition.NotElementType` latches, and while the type is an element type the view shows the controls with `meta.forElementTypes`, or a text when none is registered. The condition counts registered controls, not permitted ones.
- The document type workspace is kept when another document type is opened from the tree, and until that one has loaded its `isElement` and `structure` still hold the previous type. Use `observeOwnerIsElement` (`src/rules/owner-element-type.ts`), which answers only for the workspace's `unique`.
- Umbraco keeps the document workspace when another document is opened, so its `data` and `contentTypeUnique` can belong to the previous one: trust `data` only when its `unique` is the workspace's. Its `resetState` drops the guard rules a feature added; add them in `onApply` of the effective rules context. Keep no list of what was added: compare with the guard's `getRules()`, as the applier does.
- The workspace's structure knows the document type before `data` is there, but has nothing that ties it to a document. So the owner type counts only while there is no `data` (`documentTypeOf`).
- Only `PropertyRuleApplier` puts rules of a feature and the loading rule on the property guards, and only `BlockPropertyListHold` puts its hold there. A feature uses `target.applier`. The applier removes every rule whose unique starts with `DocTypeRules.<feature>.`, also one that something else added.
- Stop using a guard before Umbraco destroys it: its `addRules` throws afterwards. The other methods do not (read in 17.0.2 and 17.4.2), so a fake guard in a test throws on purpose for all of them.
- Umbraco's property list of a block (`block-workspace-view-edit-properties.element.ts`) adds a property again on every pass over the structure, and a deny on the view guard removes one copy: with a composition a property then may never hide (seen on Umbraco 17.9.0). `BlockPropertyListHold` works around it. Run `tests/block-guard.spec.ts` for every Umbraco version. The write guard is not affected.
- The rules contexts of the page and of a block, and every feature context on properties, are registered with the class itself (`api: MyContext`), never an import: a lazy one arrives after Umbraco's list has run, or after the rules arrived, and properties flash. Their chunks are therefore part of `entry-point.js`.
- There are two condition evaluators, `ConditionEvaluator.cs` and `condition-evaluator.ts`. A change starts with a case in `src/test/condition-cases.json`, which both test suites run. The rare differences that no case pins are in the header of the TypeScript one.
- The server resolves and filters conditions (`ShowWhenContributor`): the client gets the alias and kind of the trigger and evaluates what it gets, without looking anything up. A new reason to ignore a rule belongs in `ConditionCheck`, which the contributor, the warnings and the validation share.
- `RuleCondition` keeps no unknown members, unlike the rules sections: a new member must be added to it, to `RuleConditionModel` and to the mapper, or a save drops it.
- A condition with `isEmpty` or `isNotEmpty` must be sent without `value`; the server refuses an empty string too.
- `CompositionPropertyTypes` copies every property on each read: read it once, not per condition.
- `ShowWhenFeature` makes its first `applier.set` synchronously inside `onApply`, or properties flash. The languages it needs are not on the target: its contexts read `languages` of Umbraco's document workspace and `variantId` of the block workspace.
- Umbraco's number editor writes its value on `change`, so a property that depends on a number follows when the field is left; the textbox and textarea write on `input`. The value input of the "Show only when" box writes on `change` for text too. An E2E test must blur after `fill` in both.
- The hand-written types in `trigger-kinds.ts` are compared with the generated ones by `tsc` in `npm run build`, not by `npm test`: Vitest checks no types.
- A client test that imports the package manifests must mock `show-when.context.js`, like the contexts of `src/effective`.
- A module that both `entry-point.js` and a lazy element import, or two lazy elements, becomes a chunk of its own (`condition-evaluator`, `property-mandatory`, `not-available.element`) and belongs in the package check and its test. The bundler names it after one of its modules, and the name can change when another feature starts to import them: after a change to the imports, compare the file names of a build with the list.
- In a test, `RemovePropertyType` on a type from `IContentTypeService.Get` is not stored: set the group's `PropertyTypes` too (`DeleteSecondPropertyAsync` in `ContentTypeNotificationTests`).
- Umbraco's `structure.whenLoaded()` never settles when a composition fails to load. Whatever waits for it needs a limit.
- Umbraco destroys the contexts of an inline block that is dragged and creates no new ones: its properties follow no rule change until the page's editor is built again. Dragged while a hold is in place, it stays without properties until then.
- Warnings depend on the document type too, so an own save without rule changes gets them with one `GET` (`refreshWarnings`). It never reloads the draft.
- `UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT` and the property settings are shared with media and member types, hence the `DocTypeRules.Condition.InDocumentType` condition.
- A property view is recreated on every tab switch. State that must live as long as the property settings belongs in a `workspaceContext`, like `property-rules-edit.context.ts`.
- The client knows its own save by the internal `_workspaceEventUnique` (`src/rules/own-save-check.ts`); check it for each Umbraco version. Without the field no update saves rules: the console gets one error, and the editor a notification when there are unsaved rules.
- A document type opened in a dialog (from a document's Info tab) closes on save, but its workspace context still exists when the answer of the rules save arrives. Use the workspace's `modalContext`, not whether it is destroyed, to know that saving again is not possible.
- Effective rules are cached per document type while the content editor stays open: a rule changed in Settings shows after leaving the Content section or a browser refresh.
- The package check matches chunk names with `-????????.js` (the content hash), so that `rules-workspace.context-token` cannot stand in for `rules-workspace.context`.
- Pack fails on purpose when the client bundle has not been built.
- E2E: the backoffice renews its tokens when it loads and the server revokes the session when an old refresh token is reused, so import `test` from `tests/helpers.ts`, which hands the new ones to the next test. `umbracoApi` of the testhelpers does not work with the cookie tokens of Umbraco 17.9.
- Umbraco builds an entity action menu once and reuses it, with its conditions. A condition on an action must ask again on the reload events and `RulesSavedEvent`.
- Umbraco's document item store is not refreshed on publish or unpublish: read the published state from the server (`DocumentService.getItemDocument`).
- The protection condition starts permitted and stays permitted when loading fails, or a failing API takes the actions away from every page. The server decides.
- Collection table rows have no entity content type context; use `UMB_ENTITY_CONTEXT` in a condition on an action.
- Unpublishing one language is a publish: refuse it in `ContentPublishingNotification`, where `GetCulturesUnpublishing()` is not empty. Cancelling `ContentUnpublishingNotification` for the last language comes too late.
- A page in the recycle bin keeps `Published == true`.
- Deleting a document type raises `ContentDeletingNotification` for its pages, trashed ones too, and Umbraco ignores a cancellation; pages below them are moved to the bin without a cancelable notification. Refuse in `ContentTypeDeletingNotification`.
- Umbraco 17.0.0 returns Success for a cancelled document type deletion (17.4.2 returns `CancelledByNotification`), so tests assert state and message.
- The protection handler does not catch exceptions on purpose: a failed operation is better than an unprotected page.
- A notification handler can run before the rules table exists: package migrations run, and publish content, before `UmbracoApplicationStartingNotification`. `IRuntimeState.Level` is `Run` during them on Umbraco 17.0.0 and lower on 17.4.2, so `ProtectedTypesProvider` checks `Reason` too, but only until that notification (`RulesStartupState`): on 17.0.0 a failed package migration leaves the reason at `UpgradePackageMigrations` on a running site. Test a change here with a boot on an empty database.
- Umbraco creates entity actions with their conditions for every tree item and collection row in view: what a condition requests, it requests per visible page.
- After a rebuild of the client, restart the test site before E2E: the chunk names change and the running site keeps serving the old list of static files, so every lazy-loaded part of the package 404s.
- E2E: the test site can stop answering a `DELETE document-type` during the clean-up. Seen in a memory dump: SQLite error 517 (`SQLITE_BUSY_SNAPSHOT`), which Umbraco keeps retrying. The move test (`creation.spec.ts`) failed 2 of 17 runs; in the one trace read, `PUT document/{id}/move` was not answered. `POST document` can hang the same way, under Umbraco's `ContentRelationsUpdate`. Restart the site, remove the `DTR E2E` items through the API and run again; never reset the database. A clean-up step that fails is written to `.auth/unfinished-clean-up.json` and the next test does it again (`finishEarlierCleanUp`), so in CI a test that passes on its retry leaves nothing for the leftovers check.
- E2E: a document type created right after a language was created or deleted can answer 404, although it is stored. `createSecondLanguage` and the clean-up in `helpers.ts` wait 2 seconds.
- A document type without properties gives its pages an editor without tabs: an E2E test that clicks the Info tab needs a type with a property.
- In E2E, "not there" is also true before anything loaded. Check absence only after something visible proves that the rules arrived, or after the rules response.
- `DocTypeRules.Condition.NotHiddenByRules` starts not permitted and depends on the effective rules context: a change that keeps that context from starting hides Umbraco's preview button on every page.
- Umbraco runs the content type filters for the create dialog and also when `ContentEditingService` validates the parent on create, copy, move and restore. A refusal there never reaches a notification handler.
- The content type filter collection is a singleton that creates its filters once: a filter and everything it uses must be safe as a singleton. A filter is not told which page is moving (`IMovingPageAccessor`).
- Umbraco's `Count`, `CountChildren` and `CountDescendants` include the recycle bin.
- In `ContentCopyingNotification`, `ParentKey` of a copied descendant is the target of the whole copy; only `ParentId` is its parent.
- Unreadable rules restrict nothing in the creation restrictions, the opposite of the protection rules.
- Umbraco shows no notification for a refused duplicate or move of one page: its client turns error notifications off for them.
- `MoveEventInfo.NewParentId` is obsolete in Umbraco 17 and gone in 18.3: the Umbraco 18 branch must map `NewParentKey`.
- Umbraco's OpenAPI enum filter reads only `[EnumMember]`, not `[JsonStringEnumMemberName]` (see `CreationMode.cs`).
- The count query's integration tests run on SQLite, in CI too: the integration tests' `DatabaseType` selects the database, `DTR_SQLSERVER_CONNECTION` does not affect them. `$env:Tests__Database__DatabaseType = 'LocalDb'` runs them on SQL Server LocalDB; do that after a change to the query.
- A failing count lets the type through in `CreationRestrictionFilter` (logged) and fails the operation in `CreationNotificationHandler`. Code that catches a database exception inside an Umbraco scope must leave no scope undisposed or uncompleted: `ReadLock` can throw before the `using` starts, and `IIdKeyMap` leaves its scope uncompleted when it throws, after which Umbraco reports success for a move that is rolled back.
- `EntityBase.GetHashCode` is the same for all unsaved pages, so `Distinct()` on them is quadratic: compare by reference.
- `structure.removeContainer` is not a documented extension point. It marks the content type as edited, so that open editor no longer takes updates of the type, and it throws while the type is not in the structure.
- A property in a removed tab or group that fails validation makes Umbraco throw "Could not find the declared container ..." in a promise nothing waits for. `removed-container-rejections.ts` handles exactly that error, for removed ids only.
- The applier's `removeContainers` hides the properties under the uniques `DocTypeRules.<feature>/containers.`, apart from those of `set`; so a feature name may not contain `/`.
- Warning providers are synchronous: `GroupRulesWarningProvider` blocks on Umbraco's user group service.
- The user group pickers request the groups once per browser page; a new group shows after a refresh.
- A Rules tab control has no observable per property or container: after the rules are loaded again while it is on screen, it can show the old selection until it renders. So on a change, read the stored value again and apply only what the user switched; never store what the control shows.
- E2E: Umbraco refuses to delete a user who has logged in; the clean-up uses the test site's own endpoint.
- E2E: the trace of a failed test holds the typed password of its test user, and CI uploads traces. Never log or copy a password.
- E2E: no check of a validation pattern was found in Umbraco's client, only on the server. A test of a client message uses a maximum length.

## Left to the feature specs

The typed members of conditional mandatory with their validation, controls and enforcement (spec 8). Start at `docs/extending.md`, "Add a rule inside this package" and "Rules on properties and blocks". Known limits of the foundation are listed in `CONTRIBUTING.md`.

## Branching and releases

Trunk-based: short-lived `feature/<issue>-<slug>` and `fix/<issue>-<slug>` branches into `main`; `release/v<major>` branches for older Umbraco versions. Versions come from Nerdbank.GitVersioning (`version.json`, the version released next with a prerelease label, `17.0.0-beta.{height}`; major = Umbraco major; after a release `release.yml` opens the pull request that raises the patch). Only `release.yml` builds a stable version (`-p:PublicRelease=true`); every other build is a prerelease. Details in `CONTRIBUTING.md`.
