# Creation Restrictions Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A document type can say that its pages exist once in the CMS, once under a parent or once under a boundary ancestor; Umbraco no longer offers the type where the limit is reached and the server refuses create, copy, move and restore over it.

**Architecture:** A `creation` member on the document rules. On the server a cached provider gives the restrictions, a count query counts pages outside the recycle bin, and one decision class is used by both an `IContentTypeFilter` (create dialog and Umbraco's own validation) and a notification handler (direct `IContentService` calls, copied descendants). The filter leaves the page that the current Management API request is moving out of the count. The client adds one control to the Rules tab.

**Tech Stack:** .NET 10, Umbraco 17 (`IContentTypeFilter`, cancelable notifications, NPoco scopes), NUnit + Moq, Lit + Vitest, Playwright.

**Spec:** `docs/superpowers/specs/2026-12-25-05-creation-restrictions-design.md`

## Global Constraints

- Read `CLAUDE.md` first ("Rules" and "Things that bite"). StyleCop, licence header on every C# file, 0 warnings, classes `internal sealed`.
- Tests first: every test is seen failing before the code that makes it pass.
- "Page of type T" never includes pages in the recycle bin. Published state and languages make no difference.
- JSON values, exactly: member `creation`, `mode` one of `onceInCms`, `onceUnderParent`, `onceUnderAncestor`, `boundaryTypes` an array of document type keys. No restriction = member absent.
- Unreadable rules restrict nothing (the opposite of `Protection`). A corrupt row leaves only that type unrestricted.
- Types without a restriction, and every media and member type, pass the filter untouched and in the same order.
- Messages, exactly (`{0}` = document type name):
  - Once in CMS: `A page of type "{0}" already exists. Only one is allowed in the CMS.`
  - Once under parent: `A page of type "{0}" already exists here. Only one is allowed under the same parent.`
  - Once under ancestor: `A page of type "{0}" already exists in this part of the site. Only one is allowed there.`
- Client texts, exactly: box `Creation`; dropdown label `Allow this page`; options `Without restriction`, `Once in the CMS`, `Once under the same parent`, `Once under an ancestor`; picker label `Boundary document types`; picker description `The nearest page of one of these types above the new page marks the part of the site in which only one is allowed.`
- A new manifest alias starts with `DocTypeRules.`.
- Never reset, replace or delete the test site's database (`test-sites/Website-V17/umbraco/Data`). E2E tests create `DTR E2E …` types and pages and remove them.
- After a client rebuild, restart the test site before E2E. Stop the test site before a full `dotnet build`.
- Do not commit `.claude/`: `git add -A -- . ':!.claude'`.

## Review Focus

1. Moving the only "once in CMS" page through the Management API must work, also to the parent it already has (Umbraco validates before it short-circuits). Test in Task 4.
2. With restrictions present, the media and member "allowed at root" and "allowed children" lists are unchanged, and document types keep their order. Test in Task 4.
3. A page in the recycle bin is not counted, and restoring it is refused when another page took its place. Tests in Tasks 3, 4 and 5.
4. When the rules cannot be read, or the rules table does not exist yet, nothing is restricted and the create dialog is not emptied. Test in Task 3.
5. A copied descendant is checked under its copied parent (`ParentId`), not under the root target (`ParentKey`); a refused descendant is left out and the copy succeeds. Test in Task 5.

---

### Task 1: The `creation` member, its validation and the API

**Files:**
- Create: `src/code/Umbraco.Community.DocTypeRules.Core/Rules/CreationMode.cs`, `CreationRestriction.cs`
- Modify: `Core/Rules/DocumentRules.cs`, `BackOffice/Models/DocumentRulesModel.cs`, `BackOffice/Models/RuleModelMapper.cs`, `Infrastructure/Rules/DocTypeRulesService.cs`, `Infrastructure/Rules/RuleSetSerializer.cs` (only if the enum needs a converter), `BackOffice/Configuration/ConfigureSwaggerOptions.cs` (only if the OpenAPI test below fails)
- Create: `BackOffice/Models/CreationRestrictionModel.cs`
- Test: `Infrastructure.Tests/Rules/RuleSetSerializerTests.cs`, `BackOffice.Tests/RuleModelMapperTests.cs`, `Integration.Tests/ManagementApi/RulesApiTests.cs`, `Integration.Tests/Rules/` (the existing service tests)
- Regenerate: `BackOffice.Client/src/api`

**Interfaces — Produces:**
```csharp
internal enum CreationMode { OnceInCms, OnceUnderParent, OnceUnderAncestor }
internal sealed class CreationRestriction { public CreationMode Mode { get; set; } public List<Guid>? BoundaryTypes { get; set; } }
// DocumentRules: public CreationRestriction? Creation { get; set; }   (not written when null; part of IsEmpty)
```
API model: `creation?: { mode: 'onceInCms' | 'onceUnderParent' | 'onceUnderAncestor'; boundaryTypes?: string[] }`.

- [ ] **Step 1: Failing tests.**
  - Serializer: `Creation_round_trips` (each mode; `onceUnderAncestor` with two keys), `Creation_is_written_with_camel_case_mode` (stored JSON contains `"mode":"onceUnderAncestor"`), `No_creation_is_not_written`, `Creation_makes_the_section_not_empty`, `An_unknown_mode_makes_the_row_unreadable` (same outcome as other unreadable JSON today).
  - Mapper: `Creation_maps_in_both_directions` (null, each mode, boundary types).
  - Service/API: `Creation_is_saved_and_returned`; each rejected with status Invalid and its own error: `Once under an ancestor needs at least one boundary document type.`, `Boundary document types can only be set with once under an ancestor.`, `The boundary document type {key} does not exist.`, `The boundary document type {key} is an element type.`; an unknown `mode` string through the API gives 400; duplicates in `boundaryTypes` are stored once; `Creation_on_an_element_type_is_rejected`; `Creation_is_optional_in_the_openapi_document`.
- [ ] **Step 2:** Run `dotnet test` in `src`; expected: the new tests fail (compile errors first).
- [ ] **Step 3:** Implement. `Validate` in `DocTypeRulesService` becomes an instance method or gets the boundary types looked up before it (`IContentTypeService.GetMany` — never with an empty list, see CLAUDE.md).
- [ ] **Step 4:** `dotnet build` (0 warnings) and `dotnet test`; expected: all pass.
- [ ] **Step 5:** Start the test site, `npm run generate-client` in the client folder (see CLAUDE.md), stop the site; `src/api/types.gen.ts` has `creation?`. `npm test` passes.
- [ ] **Step 6:** Commit `feat: creation restriction on the document rules`.

### Task 2: The decision and its messages

**Files:**
- Create in `Core/Creation/`: `ICreationCountQuery.cs`, `CreationRefusal.cs`, `CreationDecision.cs`, `CreationMessages.cs`
- Test: `Infrastructure.Tests/Creation/CreationDecisionTests.cs`, `CreationMessagesTests.cs`

**Interfaces — Produces:**
```csharp
internal interface ICreationCountQuery
{
    // exceptPageId: that page and everything below it is not counted. parentId -1 is the root.
    int CountInTree(Guid documentTypeKey, int? exceptPageId);
    int CountChildren(int parentId, Guid documentTypeKey, int? exceptPageId);
    int CountBelow(int pageId, Guid documentTypeKey, int? exceptPageId);
    // The page itself or its nearest ancestor of one of the types; null when there is none or pageId is -1.
    int? NearestOfTypes(int pageId, IReadOnlyCollection<Guid> documentTypeKeys);
}
internal enum CreationRefusal { None, OnceInCms, OnceUnderParent, OnceUnderAncestor }
internal sealed class CreationDecision(ICreationCountQuery query)
{
    public CreationRefusal Decide(CreationRestriction restriction, Guid documentTypeKey, int parentId, int? exceptPageId = null);
}
internal static class CreationMessages { public static string For(CreationRefusal refusal, string documentTypeName); }
```

- [ ] **Step 1: Failing tests** with a Moq query: one test per row of the spec's Behaviour table, each at the root (`-1`) and under a parent, each with and without `exceptPageId` (assert the id is handed to the query); `OnceUnderAncestor` with no boundary found → `None` and no count asked; with a boundary → `CountBelow(boundaryId, …)`; empty or null `BoundaryTypes` → `None`. Messages: the three exact texts; `None` throws `ArgumentOutOfRangeException`.
- [ ] **Step 2:** Run; expected: fail.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run; expected: pass. Build with 0 warnings.
- [ ] **Step 5:** Commit `feat: decision for creation restrictions`.

### Task 3: Provider and count query

**Files:**
- Create: `Core/Creation/ICreationRestrictionsProvider.cs`; `Infrastructure/Creation/CreationRestrictionsProvider.cs`, `CreationCountQuery.cs`
- Modify: `Infrastructure/Extensions/UmbracoBuilderExtensions.cs` (new `AddCreation`, called from `AddDocTypeRules`)
- Test: `Infrastructure.Tests/Creation/CreationRestrictionsProviderTests.cs`; `Integration.Tests/Creation/CreationCountQueryTests.cs`

**Interfaces — Consumes:** `IDocTypeRulesStore.GetAllAsync`, `DocTypeRulesCache.Generation`, `RulesStartupState`, `IRuntimeState` (as `ProtectedTypesProvider` uses them); `ICreationCountQuery` (Task 2).
**Produces:**
```csharp
internal interface ICreationRestrictionsProvider
{
    Task<IReadOnlyDictionary<Guid, CreationRestriction>> GetAsync(CancellationToken ct);   // never throws except cancellation
}
```
Both registered as singletons, with `CreationDecision`.

- [ ] **Step 1: Failing provider tests** (Moq store, in the shape of the existing `ProtectedTypesProvider` tests): returns only types with a restriction; a null (unreadable) rule set is left out and logged as an error; the store throwing gives an empty result and a logged error, and the next call reads again; cached until `Generation` changes; while starting, a failure gives empty with a warning.
- [ ] **Step 2: Failing query tests** on Umbraco (derive from `DocTypeRulesTestBase`; build a tree with `IContentService`): `CountInTree`, `CountChildren` (root and parent), `CountBelow` each ignore trashed pages, count unpublished pages, count only the given type, and leave out `exceptPageId` with its subtree; `NearestOfTypes` returns the page itself when it is of a boundary type, else the nearest ancestor, else null; with nested boundaries the inner one wins.
- [ ] **Step 3:** Run; expected: fail.
- [ ] **Step 4:** Implement. The query reads through Umbraco's scope and repositories as `ProtectedContentQuery` does (own scope per read, nesting in a running one). If shared code with `ProtectedTypesProvider` is extracted, its tests must stay green unchanged.
- [ ] **Step 5:** Run all server tests; expected: pass, 0 warnings.
- [ ] **Step 6:** Commit `feat: creation restrictions provider and count query`.

### Task 4: The filter and the moving page

**Files:**
- Create: `Core/Creation/IMovingPageAccessor.cs`; `Infrastructure/Creation/CreationRestrictionFilter.cs`; `BackOffice/Creation/RequestMovingPageAccessor.cs`
- Modify: `Infrastructure/Extensions/UmbracoBuilderExtensions.cs` (`builder.ContentTypeFilters().Append<CreationRestrictionFilter>()`), `BackOffice/BackOfficeComposer.cs` (accessor as singleton, `AddHttpContextAccessor`)
- Test: `Infrastructure.Tests/Creation/CreationRestrictionFilterTests.cs`; `Integration.Tests/Creation/CreationFilterTests.cs`, `Integration.Tests/ManagementApi/CreationApiTests.cs`; `BackOffice.Tests/BackOfficeComposerTests.cs`

**Interfaces — Consumes:** provider, decision, `IIdKeyMap` (keys to ids).
**Produces:**
```csharp
internal interface IMovingPageAccessor { Guid? MovingPageKey { get; } }
// RequestMovingPageAccessor(IHttpContextAccessor): the "id" route value when the endpoint's ControllerActionDescriptor
// has ControllerTypeInfo == typeof(Umbraco.Cms.Api.Management.Controllers.Document.MoveDocumentController); else null.
```
A null-object accessor must exist for hosts without the BackOffice project's registration (register a default in Infrastructure with `TryAdd`, replaced by the BackOffice composer).

- [ ] **Step 1: Failing unit tests** (Moq): no restrictions → the same sequence instance back, nothing queried; restricted type refused → removed, others in the same order; a type key the provider does not know (a media type) untouched; null `parentContentKey` → `OnceInCms` decided, the other two modes let through; the accessor's key is turned into an id and handed on as `exceptPageId`; a parent key that cannot be resolved → types let through.
- [ ] **Step 2: Failing integration tests.** Through `IContentTypeService.GetAllAllowedAsRootAsync` / `GetAllowedChildrenAsync`: type present before the first page, gone after, back after the page is trashed; for each mode. Through `IMediaTypeService`: lists equal with and without restrictions. Through `IContentEditingService`: create, copy and restore over the limit return `NotAllowed`; under it succeed. Through the Management API (`CreationApiTests`, as `RulesApiTests` is set up): `PUT /document/{id}/move` of the only "once in CMS" page to another parent returns 200, and to its own parent returns 200; a second create returns 400.
- [ ] **Step 3:** Run; expected: fail.
- [ ] **Step 4:** Implement. Everything the filter depends on must be safe as a singleton.
- [ ] **Step 5:** Run all server tests; expected: pass, 0 warnings.
- [ ] **Step 6:** Commit `feat: content type filter for creation restrictions`.

### Task 5: The notification handler

**Files:**
- Create: `Infrastructure/Creation/CreationNotificationHandler.cs`
- Modify: `Infrastructure/Extensions/UmbracoBuilderExtensions.cs`
- Test: `Integration.Tests/Creation/CreationHandlerTests.cs`

**Interfaces — Consumes:** provider, decision, `CreationMessages`, `IContentTypeService` (type name for the message).
**Produces:** `INotificationAsyncHandler` for `ContentSavingNotification`, `ContentCopyingNotification`, `ContentMovingNotification`; a refusal calls `CancelOperation(new EventMessage("Doctype Rules", <message>, EventMessageType.Error))` as the protection handler does.

- [ ] **Step 1: Failing tests**, all through `IContentService`: `Save` of a new page over the limit is cancelled with the exact message, for each mode; saving an existing page of a restricted type is never refused; `Save` of two new pages that share one limit refuses the batch, and nothing is saved; `Copy` over the limit returns null; `Copy` of a branch whose descendant would exceed "once in CMS" succeeds without that descendant and what is below it; a descendant with "once under parent" copies fine into its copied parent (proves `ParentId`); `Move` of the only "once in CMS" page succeeds; `Move` of a "once under parent" page to a parent that has one is cancelled; restore of a trashed page is cancelled when another took its place and succeeds otherwise; a page of an unrestricted type costs no count query (Moq-wrapped query or a counting fake registered in the test).
- [ ] **Step 2:** Run; expected: fail.
- [ ] **Step 3:** Implement. New page = `!HasIdentity`. For a move, `exceptPageId` is the moved page's id. If the async handler turns out not to cancel in time, register synchronous handlers instead and ledger it.
- [ ] **Step 4:** Run all server tests; expected: pass, 0 warnings.
- [ ] **Step 5:** Commit `feat: refuse save, copy, move and restore over a creation restriction`.

### Task 6: Clean-up when a boundary type is deleted

**Files:**
- Modify: `Infrastructure/Rules/ContentTypeDeletedHandler.cs`
- Test: `Integration.Tests/Rules/` (next to the existing clean-up tests)

- [ ] **Step 1: Failing tests:** deleting a document type removes its key from other types' `boundaryTypes` (the rest of their rules unchanged); when it was the last key, `creation` is removed and a warning is logged with the type's key; a rule set left empty by that is deleted; a failure while cleaning one type is logged and the others are still cleaned.
- [ ] **Step 2:** Run; expected: fail.
- [ ] **Step 3:** Implement with `IDocTypeRulesStore.GetAllAsync` and `SaveAsync`/`DeleteAsync`; unreadable rule sets are skipped.
- [ ] **Step 4:** Run all server tests; expected: pass, 0 warnings.
- [ ] **Step 5:** Commit `feat: remove a deleted document type from creation boundaries`.

### Task 7: The control on the Rules tab

**Files** (in `BackOffice.Client/src`):
- Create: `creation/creation-members.ts` (+ test), `creation/creation-editor.element.ts`, `creation/manifests.ts` (+ test)
- Modify: `manifests.ts`, `localization/en.ts`
- Modify: `.github/scripts/check-package.ps1`, `.github/scripts/tests/check-package.tests.ps1` (chunk `creation-editor.element-????????.js`)

**Interfaces — Produces:**
```ts
export type CreationMode = 'onceInCms' | 'onceUnderParent' | 'onceUnderAncestor';
export interface CreationValue { mode: CreationMode | undefined; boundaryTypes: string[] }
export const readCreation = (document: RuleSection | undefined): CreationValue;
// undefined mode → { creation: undefined }; boundaryTypes only kept for onceUnderAncestor
export const creationChange = (value: CreationValue): RuleSection;
```
Manifest: `docTypeRulesDocumentEditor`, alias `DocTypeRules.DocumentEditor.Creation`, `weight: 50`, element `doc-type-rules-creation-editor`. Marks: `data-mark="dtr-creation-mode"` on the dropdown, `data-mark="dtr-creation-boundaries"` on the picker.

- [ ] **Step 1: Failing tests:** `readCreation` for absent, each mode, malformed values (→ no restriction); `creationChange` drops boundary types for the other modes and gives `creation: undefined` for no restriction; manifest alias, weight and type; the check-package cases for the missing chunk.
- [ ] **Step 2:** `npm test` and `pwsh .github/scripts/tests/check-package.tests.ps1`; expected: fail.
- [ ] **Step 3:** Implement, in the shape of `display/display-editor.element.ts`: `uui-select` for the mode; `umb-input-document-type` with `.documentTypesOnly=${true}` shown only for `onceUnderAncestor`; texts from `localization/en.ts` (the exact strings in Global Constraints).
- [ ] **Step 4:** `npm test`, `npm run build`, the check-package tests; expected: pass.
- [ ] **Step 5:** Commit `feat: creation restriction on the Rules tab`.

### Task 8: Browser tests

**Files:** `src/test/Umbraco.Community.DocTypeRules.E2E/tests/helpers.ts`, new `tests/creation.spec.ts`

- [ ] **Step 1:** Rebuild the client, start the test site (CLAUDE.md), then write the tests:
  - each mode is set on the Rules tab, saved with the document type and still there after a reload; "Once under an ancestor" with a picked boundary type;
  - "once in CMS": after one page exists the type is missing from the tree's create dialog at the root and under another page; after trashing the page it is offered again;
  - "once under parent": missing under the parent that has one, offered under a sibling parent;
  - "once under ancestor": missing anywhere below the boundary page that has one, offered below another boundary page;
  - the only "once in CMS" page is moved to another parent through the UI and ends up there;
  - duplicating it is refused: an error notification shows and no second page exists (checked through the API).
  Every "missing from the dialog" check comes after another type in the same dialog is visible, so every parent type in these tests allows a second, unrestricted child type. Use the tree's create dialog, not a list view's button.
- [ ] **Step 2:** `npx playwright test tests/creation.spec.ts`; expected: pass.
- [ ] **Step 3: Prove the tests can fail.** Make `CreationDecision.Decide` always return `None`, rebuild, restart the site, run: the "missing" tests must fail. Restore with `git checkout`, rebuild, restart.
- [ ] **Step 4:** `npm run test:e2e`; expected: all pass.
- [ ] **Step 5:** Commit `test: browser tests for creation restrictions`.

### Task 9: Docs and full verification

**Files:** `README.md`, `docs/extending.md`, `CONTRIBUTING.md`, `CLAUDE.md`, the spec (status and an "As built" section)

- [ ] **Step 1:** README: status line, a section "Creation restrictions" (the three modes, what is checked, the known limits from the spec in editor's words), the row removed from Planned rules, Clip.Umbraco and DotSee.Discipline under inspiration if not there yet. `docs/extending.md`: the `creation` member; what is internal. CONTRIBUTING.md: the limits list. CLAUDE.md: status, the `Creation` folders, `src/creation`, `tests/creation.spec.ts`, and under "Things that bite" at least: Umbraco runs content type filters on create, copy, move and restore; the filter collection is a singleton; Umbraco's count methods include the recycle bin; `ParentKey` of a copied descendant is the root target; unreadable rules restrict nothing here.
- [ ] **Step 2:** Full run, test site stopped: client `npm ci && npm test && npm run build`; in `src`: `dotnet build` (0 warnings), `dotnet test`, `dotnet pack -c Release --output ../artifacts/nuget`, `pwsh ../.github/scripts/check-package.ps1 -PackageDirectory ../artifacts/nuget`, `pwsh ../.github/scripts/tests/check-package.tests.ps1`; repo root: `pwsh scripts/check-pending-model-changes.ps1`. Expected: all pass, "No pending model changes".
- [ ] **Step 3:** Commit `docs: creation restrictions`.
