# Prevent Unpublish / Delete Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Two rules on a document type, Prevent unpublish and Prevent delete, enforced on the server and reflected in the backoffice menus.

**Architecture:** Two booleans on `DocumentRules` travel through the existing save path. On the server a pure decision class answers "may this happen" from a snapshot of the protected document types and a small content query; one notification handler class cancels Umbraco's notifications with the decision's message. In the backoffice a control on the Rules tab edits the two members, and one condition, appended to Umbraco's own action manifests, hides Unpublish, Trash and Delete by the page's document type.

**Tech Stack:** .NET 10, Umbraco 17 (`[17.0.0,18.0.0)`), NUnit + Moq, Umbraco integration tests on SQLite; Lit, Vitest, Playwright.

**Spec:** `docs/superpowers/specs/2026-12-25-03-prevent-unpublish-delete-design.md` (GitHub issue #4). Read `CLAUDE.md` ("Rules", "Things that bite") and `docs/extending.md` ("Add a rule inside this package") first.

## Global Constraints

- Tests first: every production change follows a test that was seen failing.
- Every C# file starts with the licence header; StyleCop and `src/.editorconfig` apply; `dotnet build` in `src` ends with 0 warnings. Classes are `internal sealed` unless they must be public.
- Check the Umbraco source in `C:\forks\Umbraco-CMS-release-17.4.2\Umbraco-CMS-release-17.4.2` before guessing. Everything this plan says about Umbraco was read, not run: when a test disproves it, fix the approach, ledger a ruling, keep the behaviour of the spec.
- No bypass for any user. Rules of a composition do not apply to the types that use it.
- JSON members: `preventUnpublish`, `preventDelete`. `false` is the same as absent and is not written.
- Notification category of every refusal: `Doctype Rules`. Message texts: exactly those in the spec's Messages table.
- A new manifest alias starts with `DocTypeRules.`.
- Stop the test site before `dotnet build` of the solution (it locks files in the site's `bin`). Start it only through the commands in `CLAUDE.md`.
- Server tests: `dotnet test` in `src`. Client tests: `npm test` in `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client`.
- Do not push, and do not touch `.claude/`.

## Review Focus

1. A page that is in the recycle bin keeps `Published == true`: deleting it must not be refused by Prevent unpublish (Task 3, test `Delete_of_a_trashed_published_page_ignores_prevent_unpublish`).
2. Unpublishing the last language of a page reaches `ContentPublishingNotification` first; the refusal must come there, or the page is already saved as unpublished (Task 5, test `Unpublishing_the_last_language_is_refused_and_the_page_stays_published`).
3. `IContentTypeService.GetMany` and an `IN ()` over an empty list: a site without protected types must run no content query and must not match every type (Task 3, `No_protected_types_asks_nothing`; Task 4, `Counting_with_no_types_is_zero_without_a_query`).
4. Rules changed on one server: the snapshot of protected types must follow every cache clear, also the local one after a failed announcement (Task 2, `Snapshot_is_rebuilt_after_the_cache_was_cleared`).
5. The condition answers late: a menu reused for another page must not show the previous page's answer (Task 7, `A_late_answer_for_a_previous_page_is_ignored`).

---

### Task 1: The two members on the rules model and the API

**Files:**
- Modify: `src/code/Umbraco.Community.DocTypeRules.Core/Rules/DocumentRules.cs`
- Modify: `src/code/Umbraco.Community.DocTypeRules.BackOffice/Models/DocumentRulesModel.cs`, `RuleModelMapper.cs`
- Modify (generated, by the command only): `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/src/api/**`
- Test: `src/test/Umbraco.Community.DocTypeRules.Infrastructure.Tests/Rules/RuleSetSerializerTests.cs`, `src/test/Umbraco.Community.DocTypeRules.BackOffice.Tests/RuleModelMapperTests.cs` (create), `src/test/Umbraco.Community.DocTypeRules.Integration.Tests/ManagementApi/RulesApiTests.cs`

**Interfaces:**
- Produces: `DocumentRules.PreventUnpublish`, `DocumentRules.PreventDelete` (`bool`, get/set, `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]`); the same two on `DocumentRulesModel`; generated type `DocumentRulesModel` with optional `preventUnpublish`, `preventDelete`.

- [ ] **Step 1: Failing tests.**
  - Serializer: `Prevent_rules_round_trip` (both true survive serialize/deserialize); `A_false_prevent_rule_is_not_written` (JSON of a set with both false contains neither name); `A_set_with_only_a_prevent_rule_is_not_empty` (`new DocumentRules { PreventDelete = true }.IsEmpty` is false, and with both false and no `Extra` it is true).
  - Mapper: `Prevent_rules_map_in_both_directions` (`ToRules` then `ToResponse` keeps both values and `Extra`; `ToModel(EffectiveRules)` carries them).
  - API: `Prevent_rules_are_saved_and_returned` (PUT with `document: { preventDelete: true }`, GET returns it, effective returns it); `Prevent_rules_on_an_element_type_are_rejected` (400).
- [ ] **Step 2: Run** `dotnet test` in `src`. Expected: the new tests fail (members do not exist / value lost).
- [ ] **Step 3: Implement** the members, `IsEmpty` (`!PreventUnpublish && !PreventDelete && (Extra is null || Extra.Count == 0)`), the model and the mapper in both directions.
- [ ] **Step 4: Run** `dotnet test` in `src`. Expected: all pass, 0 warnings.
- [ ] **Step 5: Regenerate the client** as `CLAUDE.md` describes (test site running, then stop it). Expected: `src/api` now has the two optional members on `DocumentRulesModel`; `npm test` and `npm run build` pass.
- [ ] **Step 6: Commit** `feat: add the prevent unpublish and prevent delete members to the rules`.

### Task 2: Which document types are protected

**Files:**
- Modify: `src/code/Umbraco.Community.DocTypeRules.Core/Rules/IDocTypeRulesStore.cs`, `src/code/Umbraco.Community.DocTypeRules.Infrastructure/Rules/DocTypeRulesStore.cs`
- Create: `src/code/Umbraco.Community.DocTypeRules.Core/Protection/ProtectedTypes.cs`, `IProtectedTypesProvider.cs`; `src/code/Umbraco.Community.DocTypeRules.Infrastructure/Protection/ProtectedTypesProvider.cs`
- Test: `src/test/...Integration.Tests/Rules/DocTypeRulesStoreTests.cs`, `src/test/...Infrastructure.Tests/Protection/ProtectedTypesProviderTests.cs`

**Interfaces:**
- Produces:
  - `Task<IReadOnlyDictionary<Guid, DocTypeRuleSet>> IDocTypeRulesStore.GetAllAsync(CancellationToken ct)`: every stored set, read from the database, not cached.
  - `internal sealed record ProtectedTypes(IReadOnlySet<Guid> PreventUnpublish, IReadOnlySet<Guid> PreventDelete)` with `bool IsEmpty` and `static ProtectedTypes None`.
  - `internal interface IProtectedTypesProvider { Task<ProtectedTypes> GetAsync(CancellationToken ct); }`
- Consumes: `DocTypeRulesCache.Generation` (it rises on every clear, on every server).

- [ ] **Step 1: Failing tests.** Store: `GetAll_returns_every_stored_set`. Provider (store mocked, real `DocTypeRulesCache` over `AppCaches.NoCache` or a mock as the existing cache tests do): `Types_with_a_rule_are_listed_per_rule`; `The_store_is_read_once_while_nothing_changes` (two calls, one `GetAllAsync`); `Snapshot_is_rebuilt_after_the_cache_was_cleared` (`cache.Clear(anyKey)` between two calls gives two reads and the new answer); `No_stored_rules_gives_None`.
- [ ] **Step 2: Run.** Expected: fail to compile / fail.
- [ ] **Step 3: Implement.** The provider is a singleton that keeps `(long generation, ProtectedTypes types)` and rebuilds when `cache.Generation` differs from the kept one; take the generation before reading the store, as `DocTypeRulesCache.Set` documents. Register it in `UmbracoBuilderExtensions` in a new private method `AddProtection`.
- [ ] **Step 4: Run** `dotnet test`. Expected: pass.
- [ ] **Step 5: Commit** `feat: list the document types that have a protection rule`.

### Task 3: The decision and its messages

**Files:**
- Create in `src/code/Umbraco.Community.DocTypeRules.Core/Protection/`: `IProtectedContentQuery.cs`, `ProtectionDecision.cs`, `ProtectionMessages.cs`, `PageInfo.cs`
- Test: `src/test/...Infrastructure.Tests/Protection/ProtectionDecisionTests.cs`, `ProtectionMessagesTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  internal sealed record PageInfo(string Name, Guid DocumentTypeKey, string DocumentTypeName, string Path, bool Published, bool Trashed);

  internal interface IProtectedContentQuery
  {
      // Pages whose path starts with "{path},"; publishedOnly adds "is published". No types: 0, no query.
      int CountBelow(string path, IReadOnlySet<Guid> documentTypeKeys, bool publishedOnly);
      int CountInRecycleBin(IReadOnlySet<Guid> documentTypeKeys);
      int CountOfTypes(IReadOnlySet<Guid> documentTypeKeys);
      // The pages of these types that are not in the recycle bin, read in pages of 500.
      IEnumerable<PageInfo> PagesOfTypes(IReadOnlySet<Guid> documentTypeKeys);
  }

  internal sealed class ProtectionDecision(IProtectedContentQuery query)
  {
      // Each returns null when allowed, otherwise the message.
      public string? Unpublish(PageInfo page, ProtectedTypes types);
      public string? Trash(PageInfo page, ProtectedTypes types);
      public string? Delete(PageInfo page, ProtectedTypes types);
      public string? EmptyRecycleBin(ProtectedTypes types);
      // deleted: the type and every type that inherits from it, key and name.
      public string? DeleteDocumentType(string typeName, IReadOnlyList<(Guid Key, string Name)> deleted, ProtectedTypes types);
  }
  ```
  `ProtectionMessages`: one static method per row of the spec's Messages table, plus `const string Category = "Doctype Rules"`.

Rules, in this order per method (first hit wins):
- `Unpublish`: own type in `PreventUnpublish` → page-itself text; `CountBelow(path, PreventUnpublish, publishedOnly: true) > 0` → pages-below text ("unpublished", "Prevent unpublish").
- `Trash`: own type in `PreventDelete` → delete text; `Published` and own type in `PreventUnpublish` → published text; `CountBelow(path, PreventDelete, false) > 0` → below ("deleted", "Prevent delete"); `CountBelow(path, PreventUnpublish, true) > 0` → below ("deleted", "Prevent unpublish").
- `Delete`: as `Trash`, but both Prevent unpublish checks only when `!Trashed`.
- `EmptyRecycleBin`: `CountInRecycleBin(PreventDelete) > 0`.
- `DeleteDocumentType`: for the first deleted type that is in either set and has `CountOfTypes({key}) > 0` → own-rule text with that type's name and count. Otherwise for each page of `PagesOfTypes(deleted keys)`: the two below checks of `Trash`; first hit → pages-below text for the type. **Ruling in this plan:** pages of the type that are already in the recycle bin are skipped here, because the pages below them are in the bin already and are not lost.
- `types.IsEmpty` → every method returns null without touching `query`.

- [ ] **Step 1: Failing tests**, query mocked with Moq (strict for the "asks nothing" tests): one test per rule line above, named for the rule (for example `Trash_of_a_published_page_with_prevent_unpublish_is_refused`), the allowed counterparts (`Unpublish_of_an_unprotected_page_without_protected_pages_below_is_allowed`, `Trash_of_an_unpublished_page_with_prevent_unpublish_is_allowed`), plus `Delete_of_a_trashed_published_page_ignores_prevent_unpublish`, `No_protected_types_asks_nothing`, `Document_type_with_a_rule_but_without_pages_can_be_deleted`, `Document_type_whose_inheriting_type_is_protected_is_refused`, `Document_type_with_a_protected_page_below_one_of_its_pages_is_refused`. Messages: each text equals the spec's with names filled in, singular and plural as written ("page(s)").
- [ ] **Step 2: Run.** Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test`. Expected: pass.
- [ ] **Step 5: Commit** `feat: decide whether a protected page may be unpublished or deleted`.

### Task 4: The content query

**Files:**
- Create: `src/code/Umbraco.Community.DocTypeRules.Infrastructure/Protection/ProtectedContentQuery.cs`
- Test: `src/test/...Integration.Tests/Protection/ProtectedContentQueryTests.cs` (derives from `DocTypeRulesTestBase`)

**Interfaces:**
- Consumes: `IProtectedContentQuery` (Task 3).
- Produces: `internal sealed class ProtectedContentQuery(ICoreScopeProvider scopeProvider, IDocumentRepository documents, IIdKeyMap idKeyMap) : IProtectedContentQuery`, registered as singleton in `AddProtection`.

Approach: each method opens `scopeProvider.CreateCoreScope(autoComplete: true)` (it nests in the scope of the running operation), turns the keys into ids with `idKeyMap.GetIdForKey(key, UmbracoObjectTypes.DocumentType)` (skip failures), and counts with

```csharp
IQuery<IContent> query = scopeProvider.CreateQuery<IContent>()
    .Where(x => x.Path.SqlStartsWith(prefix, TextColumnType.NVarchar))
    .Where(x => ids.Contains(x.ContentTypeId));   // ids is a List<int>
// publishedOnly: .Where(x => x.Published)
return documents.Count(query);
```

`prefix` is `path + ","`; the recycle bin's is `Constants.System.RecycleBinContentPathPrefix`. `PagesOfTypes` pages through `documents.GetPage` (or `IContentService.GetPagedOfTypes` if the repository cannot be used cleanly; the spec leaves that open) and skips trashed pages. An empty id list returns 0 / nothing before any query.

- [ ] **Step 1: Failing tests** on a small tree built with `ContentTypeBuilder` / `ContentBuilder` (parent type A, child type B, grandchild type B): `Counts_pages_of_the_types_below_a_page` (2), `Does_not_count_the_page_itself`, `Does_not_count_a_sibling_whose_path_only_starts_alike` (ids 1 and 10 style: build until two sibling ids share a prefix, or assert on the `,`), `Published_only_counts_published_pages`, `Counts_pages_of_the_types_in_the_recycle_bin`, `Counts_all_pages_of_types_bin_included`, `Pages_of_types_leaves_out_trashed_pages`, `Counting_with_no_types_is_zero_without_a_query` (repository mocked strict in a plain unit test in `Infrastructure.Tests`).
- [ ] **Step 2: Run.** Expected: fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test`. Expected: pass.
- [ ] **Step 5: Ledger a ruling** `Task 4: Ruling: the count query is tested on SQLite only — the Umbraco integration host of this repo runs on SQLite, and the query goes through Umbraco's own query translator — cost if wrong: a SQL Server-only failure of the LIKE or IN shows on a real site first`. The spec asks for SQL Server too; if `DTR_SQLSERVER_CONNECTION` can drive the Umbraco test database without new infrastructure, do that instead and drop the ruling.
- [ ] **Step 6: Commit** `feat: count protected pages below a page, in the recycle bin and per type`.

### Task 5: The notification handler

**Files:**
- Create: `src/code/Umbraco.Community.DocTypeRules.Infrastructure/Protection/ProtectionNotificationHandler.cs`
- Modify: `src/code/Umbraco.Community.DocTypeRules.Infrastructure/Extensions/UmbracoBuilderExtensions.cs` (`AddProtection`)
- Test: `src/test/...Integration.Tests/Protection/ProtectionTests.cs`, `src/test/...Infrastructure.Tests/Protection/ProtectionNotificationHandlerTests.cs`

**Interfaces:**
- Consumes: `IProtectedTypesProvider.GetAsync`, `ProtectionDecision` (registered as singleton here), `ProtectionMessages.Category`.
- Produces: `internal sealed class ProtectionNotificationHandler(IProtectedTypesProvider types, ProtectionDecision decision, IContentTypeService contentTypes, ILogger<ProtectionNotificationHandler> logger)` implementing `INotificationAsyncHandler<>` for `ContentUnpublishingNotification`, `ContentPublishingNotification`, `ContentMovingToRecycleBinNotification`, `ContentDeletingNotification`, `ContentEmptyingRecycleBinNotification`, `ContentTypeDeletingNotification`.

Behaviour:
- Returns at once when the snapshot `IsEmpty`.
- `PageInfo` from `IContent`: `Name ?? string.Empty`, `ContentType.Key`, `ContentType.Name ?? ContentType.Alias`, `Path`, `Published`, `Trashed`.
- Publishing: only entities for which `GetCulturesUnpublishing()` is not empty go to `decision.Unpublish`.
- Moving to recycle bin: `MoveInfoCollection` entities → `Trash`. Deleting: `DeletedEntities` → `Delete`. Emptying: `EmptyRecycleBin`; this notification has no `CancelOperation`, set `Cancel = true` and add the message to `Messages`.
- Content type deleting: for each `DeletedEntities` type, `deleted` = the type plus `contentTypes.GetDescendants(type.Id, andSelf: false)`.
- The first refusal cancels the whole notification: `CancelOperation(new EventMessage(ProtectionMessages.Category, message, EventMessageType.Error))`, and logs at information level: operation, page or type key, message.
- No try/catch: an exception fails the operation (the spec: never fail open).

- [ ] **Step 1: Failing integration tests** through `IContentService` / `IContentTypeService`, rules stored through `IDocTypeRulesService.SaveAsync`. Each asserts the result is not successful, the state is unchanged, and the event message text. Names:
  `Unpublishing_a_protected_page_is_refused`, `Unpublishing_the_parent_of_a_published_protected_page_is_refused`, `Unpublishing_one_language_is_refused`, `Unpublishing_the_last_language_is_refused_and_the_page_stays_published`, `Trashing_a_page_with_prevent_delete_is_refused`, `Trashing_a_published_page_with_prevent_unpublish_is_refused`, `Trashing_an_unpublished_page_with_prevent_unpublish_is_allowed`, `Trashing_the_parent_of_a_protected_page_is_refused`, `Deleting_a_protected_page_is_refused`, `Deleting_a_page_in_the_recycle_bin_whose_type_got_the_rule_later_is_refused_and_it_can_be_restored`, `Emptying_the_recycle_bin_with_a_protected_page_deletes_nothing`, `Emptying_the_recycle_bin_without_protected_pages_works`, `A_scheduled_unpublish_of_a_protected_page_leaves_it_published` (`PerformScheduledPublish`), `Deleting_a_protected_document_type_with_pages_is_refused`, `Deleting_a_protected_document_type_without_pages_works`, `Deleting_a_type_whose_inheriting_type_is_protected_is_refused`, `Deleting_a_type_with_a_protected_page_below_its_pages_is_refused`, `A_rule_on_a_composition_does_not_protect_the_types_that_use_it`, `Switching_the_rule_off_allows_the_action_again`, `Moving_copying_and_saving_a_protected_page_work`.
  Unit: `Without_protected_types_nothing_is_asked` (decision's query mock strict, every notification handled, none cancelled).
- [ ] **Step 2: Run.** Expected: the refusal tests fail (operations succeed).
- [ ] **Step 3: Implement** and register the six handlers with `builder.AddNotificationAsyncHandler<TNotification, ProtectionNotificationHandler>()`. If an async handler does not cancel a synchronously published notification on Umbraco 17.0.0, switch to `INotificationHandler<>` and ledger the ruling.
- [ ] **Step 4: Run** `dotnet test` in `src`. Expected: all pass, 0 warnings.
- [ ] **Step 5: Commit** `feat: refuse unpublish and delete of protected pages on the server`.

### Task 6: The control on the Rules tab

**Files:**
- Create in `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/src/protection/`: `protection-members.ts`, `protection-members.test.ts`, `protection-editor.element.ts`, `manifests.ts`, `manifests.test.ts`
- Modify: `src/manifests.ts`, `src/localization/en.ts`, `.github/scripts/check-package.ps1` and `.github/scripts/tests/check-package.tests.ps1`

**Interfaces:**
- Consumes: `UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT` (`document` observable, `setDocument(partial)`), `RuleSection` from `rules/rules-draft.ts`.
- Produces:
  ```ts
  export type ProtectionMember = 'preventUnpublish' | 'preventDelete';
  export const readProtection = (document: RuleSection | undefined): Record<ProtectionMember, boolean>;
  // Off is `undefined`, so the member is removed and an empty section is not stored.
  export const protectionChange = (member: ProtectionMember, on: boolean): RuleSection;
  ```
  Manifest: type `docTypeRulesDocumentEditor`, alias `DocTypeRules.DocumentEditor.Protection`, element lazy-loaded, tag `doc-type-rules-protection-editor`.
  Localization keys (`docTypeRules_…`): `protectionHeadline` "Protection"; `preventUnpublish` "Prevent unpublish"; `preventUnpublishDescription` and `preventDelete` "Prevent delete"; `preventDeleteDescription`: the two descriptions exactly as in the spec ("What the editor sees").

- [ ] **Step 1: Failing tests.** `readProtection`: only `true` counts (`'true'`, `1`, missing → false). `protectionChange('preventDelete', true)` is `{ preventDelete: true }`, with `false` it is `{ preventDelete: undefined }`. Manifest test: the alias and type; the existing alias-prefix test covers the prefix.
- [ ] **Step 2: Run** `npm test`. Expected: fail.
- [ ] **Step 3: Implement.** The element is a `uui-box` with headline and two `umb-property-layout` rows (label, description, `uui-toggle` in the editor slot); it observes `document`, renders `readProtection`, and on change calls `setDocument(protectionChange(...))`. Each toggle gets `data-mark="dtr-prevent-unpublish"` / `"dtr-prevent-delete"` for the E2E tests.
- [ ] **Step 4: Run** `npm test && npm run build`. Expected: pass; note the new chunk name(s) in the output and add them to the package check and its test in the `-????????.js` form; `pwsh .github/scripts/tests/check-package.tests.ps1` passes.
- [ ] **Step 5: Commit** `feat: add the protection switches to the Rules tab`.

### Task 7: Hiding the actions

**Files:**
- Create in `src/.../BackOffice.Client/src/protection/`: `action-permitted.ts` + test, `protection-rules.context.ts` + test, `protection-rules.context-token.ts`, `document-not-protected.condition.ts` + test, `append-conditions.ts` + test
- Modify: `src/effective/effective-rules-loader.ts` + test (add `forget`), `src/protection/manifests.ts` + test, `src/entry.ts` + `entry.test.ts`, the package check and its test

**Interfaces:**
- Consumes: `EffectiveRulesLoader`, `loadEffectiveRules`, `createLoadEffectiveRules`, `RulesSavedEvent`, `UMB_ACTION_EVENT_CONTEXT`, `UMB_ENTITY_CONTEXT`, `UmbDocumentItemRepository`.
- Produces:
  ```ts
  // effective-rules-loader.ts
  forget(unique: string): void;   // also an answer that is still on its way

  // action-permitted.ts
  export type ProtectedAction = 'unpublish' | 'trash' | 'delete';
  export type ProtectionState = { preventUnpublish: boolean; preventDelete: boolean; published: boolean };
  export const isActionPermitted = (action: ProtectedAction, state: ProtectionState): boolean;
  export const isPublished = (variants: Array<{ state?: string | null }>): boolean; // PUBLISHED or PUBLISHED_PENDING_CHANGES

  // protection-rules.context.ts — manifest type `globalContext`, alias `DocTypeRules.GlobalContext.ProtectionRules`
  export class DocTypeRulesProtectionRulesContext extends UmbContextBase {
    forContentType(unique: string): Promise<EffectiveRules | undefined>; // undefined when loading failed
  }
  // token UMB_DOCTYPE_PROTECTION_RULES_CONTEXT, context alias 'DocTypeRules.ProtectionRulesContext'

  // condition alias 'DocTypeRules.Condition.DocumentNotProtected', config { alias, rule: ProtectedAction }

  // append-conditions.ts
  export const PROTECTED_ACTIONS: Array<{ alias: string; rule: ProtectedAction }>;
  export const appendProtectionConditions = (registry: { appendCondition(alias: string, condition: unknown): void }): void;
  ```
  `PROTECTED_ACTIONS`: `Umb.EntityAction.Document.Unpublish` and `Umb.Document.WorkspaceActionMenuItem.Unpublish` → `unpublish`; `Umb.EntityAction.Document.RecycleBin.Trash` → `trash`; `Umb.EntityAction.Document.Delete` → `delete`.

Rules:
- `isActionPermitted`: `unpublish` → `!preventUnpublish`; `trash` → `!preventDelete && !(preventUnpublish && published)`; `delete` → `!preventDelete`.
- The context forgets a type in its loader when a `RulesSavedEvent` names it.
- The condition starts and stays **permitted** until it knows better: while loading, without an entity, when the item or the rules cannot be loaded. It takes `unique` from `UMB_ENTITY_CONTEXT`, the item from the document item repository (prefer its observable, so a publish or unpublish updates the answer), the rules from the protection rules context. An answer that arrives after `unique` changed is dropped.
- `appendProtectionConditions` passes a new config object per manifest; `entry.ts` calls it in `onInit` after `registerMany`.

- [ ] **Step 1: Failing tests.** `isActionPermitted`: the full table (3 actions × the 8 states). `isPublished`: both states, `DRAFT`, `NOT_CREATED`, empty. Loader: `forget_makes_the_next_load_ask_again`, `forget_drops_an_answer_that_is_on_its_way`. Context (Umbraco modules mocked as in `effective-rules.context.test.ts`): `asks_once_per_type`, `asks_again_after_the_rules_of_that_type_were_saved`, `keeps_other_types_after_a_save`. Condition (with `condition-base.stub.ts`; extend the stub only if needed): `is_permitted_before_anything_is_known`, `is_not_permitted_for_unpublish_on_a_type_with_prevent_unpublish`, `trash_is_not_permitted_on_a_published_page_with_prevent_unpublish`, `trash_is_permitted_on_an_unpublished_page_with_prevent_unpublish`, `stays_permitted_when_the_rules_cannot_be_loaded`, `stays_permitted_when_the_page_cannot_be_loaded`, `A_late_answer_for_a_previous_page_is_ignored`. Append: `appends_one_condition_per_action_with_its_own_config_object`. Entry: `onInit` appends the conditions.
- [ ] **Step 2: Run** `npm test`. Expected: fail.
- [ ] **Step 3: Implement.** Check in the Umbraco source that the workspace action menu item gets `UMB_ENTITY_CONTEXT`; if it does not, let the condition fall back to `UMB_DOCUMENT_WORKSPACE_CONTEXT`'s `unique` and add a test for it.
- [ ] **Step 4: Run** `npm test && npm run build`, add the new chunks to the package check and its test, run its test. Expected: pass.
- [ ] **Step 5: Commit** `feat: hide unpublish, trash and delete on protected pages`.

### Task 8: E2E

**Files:**
- Create: `src/test/Umbraco.Community.DocTypeRules.E2E/tests/protection.spec.ts`
- Modify: `src/test/Umbraco.Community.DocTypeRules.E2E/tests/helpers.ts` (requests on `Backend` to create, publish, trash and delete documents and to read one; locators for the two toggles and for a page's action menu), `leftovers.teardown.ts` if it must also remove documents

**Interfaces:**
- Consumes: `test`, `Backend`, `openDocumentType`, `openRulesTab`, `saveWithRules` from `helpers.ts`; the `data-mark` attributes of Task 6.

Each test creates its own document types and pages through the API and removes them (rule off first, or the delete is refused).

- [ ] **Step 1: Write the tests:**
  1. `the switches save with the document type`: switch both on, Save, reload, both are on; GET of the rules has both members.
  2. `a protected page does not offer unpublish, trash and delete`: published page of a protected type and one of an unprotected type; open the tree menu and the workspace action menu of each; the three actions are absent for the first (Trash, Unpublish; Delete in the recycle bin for a page trashed before the rule was set) and present for the second.
  3. `trashing the parent of a protected page is refused with the package's message`: the action is visible; after confirming, a notification with headline "Doctype Rules" and the pages-below text shows, and the parent is still in the tree.
  4. `a bulk trash skips the protected page`: a collection with one protected and one unprotected child; select both, Trash; the unprotected one is gone, the protected one remains, and the package's message shows.
  5. `switching the rule off brings the actions back without a reload`: with the Content section open before, switch the rule off in Settings, go back, the menu has Unpublish again.
  6. `the server refuses a direct delete`: `DELETE` on the Management API for a protected page answers 400.
- [ ] **Step 2: Run** against the running test site (`npm run test:e2e` in the E2E folder, see `CLAUDE.md`). Expected: the 6 new tests and the existing 17 pass. If a collection view needs a document type configured for it, create that through the API in the test.
- [ ] **Step 3: Commit** `test(e2e): cover the protection rules`.

### Task 9: Documentation and full verification

**Files:**
- Modify: `README.md` (feature list: what the two rules do and do not do; credits for Content Protector, Our.Umbraco.NodeDefender, DotSee.Discipline, Cogworks.ContentGuard / ContentLock), `docs/extending.md` (the protection members are typed members; the new condition and global context are internal, not public contract), `CONTRIBUTING.md` (known limits from the spec's "Known limits"), `CLAUDE.md` (status paragraph: the first rule exists; "Where things are": `*.Core/Protection`, `*.Infrastructure/Protection`, `src/protection`; "Things that bite": the points below), the spec (an "As built" section listing every ledgered ruling).

"Things that bite" to add: a trashed page keeps `Published`; unpublishing a language is cancelled at `ContentPublishingNotification`; deleting a document type ignores a cancelled content deletion and trashes pages below without a cancelable notification; the protection handler must not swallow exceptions; collection table rows have no entity content type context.

- [ ] **Step 1: Write the docs.**
- [ ] **Step 2: Verify from a clean tree**, test site stopped: in the client folder `npm ci && npm test && npm run build`; in `src`: `dotnet build` (0 warnings), `dotnet test`, `dotnet pack -c Release --output ../artifacts/nuget` into an emptied folder, `pwsh ../.github/scripts/check-package.ps1 -PackageDirectory ../artifacts/nuget`, `pwsh ../.github/scripts/tests/check-package.tests.ps1`; `pwsh scripts/check-pending-model-changes.ps1` (expected: no pending changes, the rules are JSON). Then the test site and `npm run test:e2e`. Expected: everything passes.
- [ ] **Step 3: Commit** `docs: describe the protection rules`.
