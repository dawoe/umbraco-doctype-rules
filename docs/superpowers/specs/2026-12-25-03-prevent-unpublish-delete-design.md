# Spec 3: Prevent unpublish / delete

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2 (foundation, built).
GitHub issue: #4. Status: built; see [As built](#as-built).

Lines marked **(my call)** were decided by the author of this spec, not by the product owner. Everything about
Umbraco's behaviour comes from reading the Umbraco 17.4.2 source, not from running it; the plan must prove each point
with a test.

## Intent

Some pages must never disappear: the home page, a settings node, the page a hard-coded link points to. Today any
editor with the right permission can unpublish or delete them, and the damage shows on the live site. This piece lets
the person who builds the site mark a document type so that its pages cannot be unpublished, cannot be deleted, or
both.

It is the first real rule of the package, so it is also the first user of the foundation's extension points: typed
members on `DocumentRules`, a control on the document type's Rules tab, enforcement on the server and in the editor.

## Goals

- Two rules on a document type: **Prevent unpublish** and **Prevent delete**. Each is a switch, off by default.
- The server refuses every route to an unpublished or deleted protected page, whoever asks and through whatever code
  path uses Umbraco's content service with notifications.
- The editor does not offer Unpublish, Trash and Delete on a protected page where that can be known from the page's
  document type.
- A refusal says which page, which rule, and that the rule is switched off on the document type.

## Non-goals

- A bypass for administrators or any user group. The only way around a rule is to switch it off on the document type.
- Protecting a single page. The rule is per document type.
- Protecting against move, rename, copy, sort, rollback, saving or publishing changes.
- Element types. The Rules tab already shows a text for them and the server already rejects document rules on them.
  Library element types on Umbraco 18 belong to spec 13.
- Hiding the actions on a page that is only protected because of a page below it (see Approaches).

## Anti-goals

- A page that looks unprotected in the editor and is then refused without an explanation.
- A noticeable delay on trash, delete or unpublish on sites that do not use the rules.
- Code that runs with notifications suppressed is not stopped, and the docs must not suggest otherwise.

## Behaviour

"Protected against unpublish" means: the page's document type has Prevent unpublish. "Protected against delete"
means: its type has Prevent delete. The rules of a composition do not apply to the types that use it (foundation
rule for document-level rules).

| The editor tries to | Refused when |
|---|---|
| Unpublish a page, entirely or one language | the page is protected against unpublish; or a published page below it is |
| Move a page to the recycle bin | the page is protected against delete; or it is published and protected against unpublish; or a page below it is protected against delete; or a published page below it is protected against unpublish |
| Delete a page (from the recycle bin, or directly through the API) | the page or a page below it is protected against delete; or, when the page is not in the recycle bin, it or a page below it is published and protected against unpublish |
| Empty the recycle bin | a page in the bin is protected against delete. Nothing is deleted |
| Delete a document type | the type, or a type that inherits from it, has either rule and pages of it exist, in the recycle bin included; or a page of those types has a page below it that is protected against delete, or published and protected against unpublish |
| Let a scheduled unpublish date pass | as for unpublish. The page stays published |

Decided earlier, repeated here:

- Unpublishing one language of a multi-language page counts as unpublishing.
- No bypass, administrators included.
- A protected page protects its ancestors from being trashed or deleted.

New in this spec:

1. **Prevent unpublish also protects ancestors (my call).** Unpublishing or trashing a parent takes every page below
   it offline. So both are refused while a published page protected against unpublish is below. This holds for
   unpublishing one language of the parent too, whatever languages the page below has: the check does not look at
   languages. If wrong: a parent with a protected child can only be unpublished after the rule is switched off.
2. **Deleting a document type (my call).** When a type is deleted, Umbraco deletes all pages of that type and of
   the types that inherit from it, moves the pages below them to the recycle bin without a notification that can be
   cancelled, and ignores a refusal of the content deletion. So the deletion of the type itself is refused, in two
   cases:
   - the type or an inheriting type has either rule and pages of it exist. The check is "either rule", not a precise
     one per rule, because the person is already in Settings and switching the rule off is one click;
   - a page of those types has a protected page of another type below it, by the same test as for trashing a page.
3. **Scheduled unpublish (my call).** A protected page that reaches its "Unpublish at" date is refused like a manual
   unpublish. Umbraco then clears the date and does not retry. The date field stays visible in the schedule dialog;
   the refusal is in the log only, since no editor is present.
4. **Rule switched on after a page was trashed (my call).** A page of a type with Prevent delete that already is in
   the recycle bin can be restored, cannot be deleted, and blocks emptying the bin.
5. **Bulk actions.** Umbraco's bulk Unpublish and Trash send one request per page. Protected pages are refused one by
   one and the others go through.
6. **Not blocked:** move, copy, sort, rollback, version clean-up, restore from the recycle bin, and unpublishing or
   deleting a page that is neither protected nor above a protected page.

### What the editor sees

- **Rules tab** of a document type: a box "Protection" with two switches, each with one line of explanation:
  - *Prevent unpublish*: "Pages of this type cannot be unpublished. A published page can also not be moved to the
    recycle bin, and a page above it cannot be unpublished or trashed."
  - *Prevent delete*: "Pages of this type cannot be moved to the recycle bin or deleted. A page above it can also
    not be trashed or deleted."
  They save with the document type's Save button, like every rule.
- **Menus** of a page (tree, workspace header, collection card and row):
  - Unpublish is gone when the page is protected against unpublish. This includes the Unpublish item under the
    workspace's Save and publish button.
  - Trash is gone when the page is protected against delete, or published and protected against unpublish.
  - Delete (in the recycle bin) is gone when the page is protected against delete.
- **Still visible, refused by the server:** the actions on a page above a protected page; the bulk actions; Empty
  recycle bin; the "Unpublish at" date.
- **A refusal** is a notification with headline "Doctype Rules" and one of the texts under Messages. On unpublish and
  on empty recycle bin Umbraco adds its own generic error next to it; that cannot be suppressed.
- A rule changed in Settings applies to the menus in the same browser tab at once. Another tab or another user sees
  it after a refresh; until then the server still refuses or allows correctly.

### Messages

English only on the server in this version **(my call)**: Umbraco's server-side text files would be the only reason
for a language folder in the package, and the client texts can be translated already. The texts live in one class.

| Case | Text |
|---|---|
| Page itself, unpublish | "{page}" cannot be unpublished: its document type "{type}" has the rule "Prevent unpublish". Switch the rule off on the document type first. |
| Page itself, trash or delete, rule Prevent delete | "{page}" cannot be deleted: its document type "{type}" has the rule "Prevent delete". Switch the rule off on the document type first. |
| Page itself, trash or delete, published and Prevent unpublish | "{page}" cannot be deleted while it is published: its document type "{type}" has the rule "Prevent unpublish". Switch the rule off on the document type first. |
| Pages below | "{page}" cannot be {unpublished/deleted}: {n} page(s) below it are protected by the rule "{rule}". |
| Empty recycle bin | The recycle bin cannot be emptied: {n} page(s) in it are protected by the rule "Prevent delete". Restore them or switch the rule off on their document type. |
| Document type, own rule | The document type "{type}" cannot be deleted: "{protected type}" has a protection rule and {n} page(s) of that type exist. Switch the rules off first. |
| Document type, pages below | The document type "{type}" cannot be deleted: its pages would be deleted, and page(s) below them are protected by the rule "{rule}". |

The pages-below text gives a number and the rule, not the names of the pages or their types **(my call)**: that keeps
the check at one count query per rule.

## Approaches

**How the editor decides to hide the actions** (chosen by the product owner):

1. **By document type (chosen).** The condition finds the page's document type and reads that type's effective
   rules, which the client caches per type. Exact for the page itself, including "published and protected against
   unpublish". It cannot know about pages below; there the server refuses with a message. No new endpoint.
2. **Ask the server per page.** A new endpoint answers what may be done with a page, the pages below included. Exact
   menus, at the price of a request and a count query for every menu and collection row, and one more endpoint to
   keep stable. Rejected: the case it adds is rare and already ends in a clear refusal.
3. **Hide nothing, only refuse.** Rejected: the brief asks to remove the actions from the UI.

**How the server finds protected pages below** (my call):

1. **One count query per rule (chosen)**: pages whose path starts with the page's path and whose type is one of the
   protected types. Skipped entirely when no type has the rule.
2. **Umbraco's navigation service** (`TryGetDescendantsKeysOfType`): in memory, but one call per protected type and
   no published state, so it needs a second lookup per key.
3. **Loading the descendants**: rejected, it loads whole trees.

## Design

### Rules model

- `DocumentRules` gets `PreventUnpublish` and `PreventDelete` (bool, JSON `preventUnpublish`, `preventDelete`).
  `false` is the same as absent: `IsEmpty` treats it so and it is not written to the JSON. `DocumentRulesModel` and
  `RuleModelMapper` get the same members; the client is regenerated.
- No new validation: the foundation already rejects document rules on an element type and drops them when a type
  becomes one.
- The effective rules of a type already carry its own document rules, so the client needs no new endpoint.

### Server

The decision, the messages, `PageInfo`, `ProtectedTypes` and the interfaces are in Core. The queries, the provider of
the protected types and the notification handler are in Infrastructure. All of it is internal and registered by the
existing composer.

- **Which types are protected.** A small service answers "the ids of the document types with Prevent unpublish" and
  the same for Prevent delete, plus "has this type the rule". It reads through the rules store, so it follows the
  store's cache and its invalidation on every server. How the list of all types with a rule is obtained and cached
  is the builder's; the requirement is that an operation on a site without any protected type costs no content query,
  and at most one cached lookup.
- **The decision** is a class without Umbraco services in its signature beyond what it needs to count, so the table
  under Behaviour can be unit tested row by row. It returns "allowed" or a refusal with the message.
- **Counting below a page:** one query per rule that is in use, through `IDocumentRepository.Count` inside the
  ambient scope of the operation: path starts with `{path},`, type id in the protected ids, and for Prevent unpublish
  also published. `Published` stays true on a trashed page, so the published check is only used where the top page is
  not in the recycle bin. The recycle bin is the path of its root node.
- **Handlers**, each cancelling with an `EventMessage` (category "Doctype Rules", type error):

  | Notification | Used for |
  |---|---|
  | `ContentUnpublishingNotification` | unpublish of a whole page, or of its last language |
  | `ContentPublishingNotification`, only where `IsUnpublishingCulture` is true for a language | unpublish of one language. Must be cancelled here: a direct call to the content service completes even when the later unpublishing notification is cancelled |
  | `ContentMovingToRecycleBinNotification` | trash; carries the top page only |
  | `ContentDeletingNotification` | delete; carries the top page only |
  | `ContentEmptyingRecycleBinNotification` | empty bin; it is cancelled by setting `Cancel` and adding the message |
  | `ContentTypeDeletingNotification` | delete of a document type. The notification names only the type itself; the handler adds the types that inherit from it |

  The check for pages below the pages of a deleted type covers the pages in the recycle bin too. It is up to one
  count per rule per page of those types, stopping at the first hit, and only when a type has a rule. That can be many queries on a large type **(my call)**: deleting a document
  type that has pages is rare and done by an administrator. When a type deletion passes, Umbraco then raises
  `ContentDeletingNotification` with every page of the type; the delete handler runs again there and finds nothing.

  A notification with several pages is refused as a whole when one of them is refused, with the message of the first.
  Unlike the foundation's clean-up handlers, these let an exception through: failing open would unprotect a page.
- **Not handled on purpose:** `ContentDeletingVersionsNotification` (version clean-up), `ContentMovingNotification`,
  rollback.
- Every refusal is logged at information level with the operation, a key and the message, so a refused scheduled
  unpublish can be found. The key is that of the page, of the document type, or of the recycle bin when that is
  emptied. The message names the rule, except for a document type's own rule.

### Backoffice client

- **Control.** One element registered as `docTypeRulesDocumentEditor`, alias `DocTypeRules.DocumentEditor.Protection`.
  It consumes the rules workspace context, observes `document`, and writes `preventUnpublish` / `preventDelete` with
  `setDocument`; switching off writes `undefined` so an empty section is removed. Texts in `src/localization/en.ts`.
- **Rules outside a document workspace.** The effective rules context of the foundation lives in the document
  workspace; a tree menu has none. A `globalContext` holds, for the conditions, which document types are protected.
  It asks again after `RulesSavedEvent`. The workspace's effective rules context stays as it is.
- **Condition** `DocTypeRules.Condition.DocumentNotProtected`, with config `rule`: `unpublish`, `trash` or `delete`.
  It takes the page's key from `UMB_ENTITY_CONTEXT` and asks the global context which document types are protected.
  When none has a rule that matters, it stops there. Otherwise it resolves the page's document type through Umbraco's
  document item repository, asks the server for the variant states where they matter, and permits according to the
  table under "What the editor sees". The decision itself is a plain function with unit tests.
  - Not the entity content type context: collection table rows do not have it, and the action would vanish there for
    every page.
  - While it loads, and when the page or the rules cannot be loaded, the action is **shown (my call)**: the server
    still refuses, and hiding on failure would take Unpublish and Trash away from every page when the package's API
    is down. The cost is that an action can appear for a moment on a protected page.
  - Published means: any variant in state `PUBLISHED` or `PUBLISHED_PENDING_CHANGES`.
- **Appending.** At start-up the package appends the condition, with a new config object each, to
  `Umb.EntityAction.Document.Unpublish`, `Umb.Document.WorkspaceActionMenuItem.Unpublish` (rule `unpublish`),
  `Umb.EntityAction.Document.RecycleBin.Trash` (rule `trash`) and `Umb.EntityAction.Document.Delete` (rule `delete`).
- **Left alone:** `Umb.EntityBulkAction.Document.Unpublish`, `Umb.EntityBulkAction.Document.Trash`,
  `Umb.EntityAction.Document.RecycleBin.Empty`, `Umb.CollectionAction.Document.EmptyRecycleBin`,
  `Umb.Document.WorkspaceActionMenuItem.SchedulePublishing`.

### Known limits

- When a document type has a rule: one item request per visible page (tree item, collection row or card) whose item
  Umbraco has not cached. Not per menu: Umbraco runs the conditions for every page in view. Not batched. Accepted.
- One more request per visible page, to the server, for the published state: only for Trash on a page whose type has
  Prevent unpublish and not Prevent delete. Not batched. Accepted.
- Moving a protected published page under an unpublished page takes it offline, and deleting a language removes that
  version of a protected page. Neither is refused.
- Bulk Unpublish shows Umbraco's success notification even when pages were refused; the package's refusals appear
  next to it. Umbraco's own behaviour.
- A refused scheduled unpublish is not retried and not shown to an editor.
- Code that suppresses notifications, and direct database changes, are not stopped.
- Effective rules in an open document workspace are still cached until the workspace is left (foundation limit);
  the server decides.

## Done when

- Both switches are on the Rules tab of a document type, absent for element types, and save with the type.
- Every row of the Behaviour table is refused on the server with its message, on SQLite and SQL Server, and the
  allowed cases under "Not blocked" go through.
- The three actions are hidden as described in the tree, the workspace, and collection cards and rows; they return
  after the rule is switched off, without a browser refresh.
- A site without protected types runs no content query in the handlers.
- README (feature list, credits), `docs/extending.md`, CONTRIBUTING.md and CLAUDE.md describe the feature, and
  CLAUDE.md's status no longer says that no rule exists.

## Tests

Written first.

- **Unit (server):** the decision, one test per row of the Behaviour table and per allowed case; `IsEmpty` with the
  new members; the mapper in both directions; the messages.
- **Integration (Umbraco, SQLite; the count query also run by hand on SQL Server):** each handler through `IContentService` and
  `IContentTypeService`: page itself, page below, published and unpublished below, page in the recycle bin, empty
  bin with and without a protected page, one language of a multi-language page, the last language, a scheduled
  unpublish, delete of a document type with and without pages, of a type whose inheriting type is protected, of an unprotected type with a protected page of another type below one of its pages, a rule on a composition that must not apply, and a
  site without protected types (no query).
- **Unit (client):** the permit function for every rule and state, including "still loading" and "failed"; the
  control writes and clears the members; the global lookup forgets a type on `RulesSavedEvent`; the manifest test for
  the new aliases.
- **E2E:** switch both rules on and reload; Unpublish, Trash and Delete are gone in the tree and the workspace for a
  protected page and present for another; trashing the parent of a protected page shows the package's message;
  a bulk Trash in a collection with one protected page trashes the other and reports the protected one; switching
  the rule off brings the actions back.

## Left to the builder

Class and file names, the shape of the protected-types lookup and its cache, the exact query (the repository count,
or `GetPagedOfTypes` / `GetPagedDescendants` with page size 1 if the repository cannot be used cleanly), the layout
of the control, and whether the workspace menu item can use the same condition unchanged.

## Inspiration

Content Protector, Our.Umbraco.NodeDefender, DotSee.Discipline, Cogworks.ContentGuard / ContentLock: the idea of
cancelling content notifications to protect nodes. No code was taken.

## As built

Decisions taken while building that changed or settled something in the plan or in this spec. Where the text above
differs, this section and the code are right.

1. **Tests of the decision.** The plan left open where the tests of the Core decision class live. They are in the
   Infrastructure test project; Core's internals are visible to it. No difference from this spec.
2. **Optional members in the OpenAPI document.** Umbraco's schema filter makes every non-nullable property required,
   so the generated client demanded `preventUnpublish` and `preventDelete`. A document filter of the package makes
   them optional, for `DocumentRulesModel` only. The test project of the back office sees its internals. This spec
   only says that the client is regenerated.
3. **Count query on SQL Server.** CI runs the query tests on SQLite only. They were run once by hand on a local SQL
   Server and passed. This differs from "the count query also on SQL Server" under Tests. The handlers have not been
   run on SQL Server, which "Done when" asks for.
4. **Reading the pages of a type** uses the `IDocumentRepository.GetPage` overload with six arguments, the only one
   in Umbraco 17.0.0. It is obsolete in 17.4.2 and removed in 19, so it must change on the Umbraco 19 branch.
5. **Locks.** Each read takes a read lock on the content tree. When a document type is deleted, that happens before
   Umbraco's write lock, so two type deletions at the same moment can deadlock on SQL Server. One of them fails with
   an exception; nothing is left unprotected. This spec does not mention it.
6. **Pages in the recycle bin count when a document type is deleted.** The plan skipped them in the check for
   protected pages below. They are checked, with the same test as for Delete, because Umbraco asks to delete them
   with the others and cannot finish deleting the type when that is refused. This matches the Behaviour table.
7. **Umbraco 17.0.0 reports success** (`IContentTypeService.DeleteAsync`) for a refused document type deletion;
   17.4.2 reports that a notification cancelled it. The type and its pages stay. The backoffice was checked on
   Umbraco 17.9 only: it shows the refusal and no success message. This spec assumes the refusal is always visible.
8. **The published state comes from the server**, not from the document item repository, because Umbraco's cached
   item is not refreshed on publish. The repository still gives the document type. The extra request is made only
   for Trash on a page whose type has Prevent unpublish and not Prevent delete.
9. **Rules that cannot be read at start-up.** Umbraco runs package migrations before the rules table is created, and a
   starter kit can publish pages in one. A fresh install of the test site failed to boot on that. Now a publish that
   takes no language offline does not read the rules at all. For the other operations: when the rules cannot be read
   while Umbraco is starting or upgrading, nothing is protected, a warning is logged and the answer is not kept. On a
   running site the operation fails and an error is logged. Umbraco 17.0.0 runs package migrations at runtime level
   `Run`, so the reason of the level is checked too, but only until start-up is done: after a failed package migration
   the reason stays an upgrade on a site that runs.
10. **A stored row that cannot be read** protects its document type with both rules, and an error is logged that names
    the type and the repair: switch a rule on on its Rules tab and save, then switch off what is not wanted and save
    again. A save without a change sends no rules and repairs nothing. Before, such a type was not protected.
11. **An endpoint for the protected types**, `GET /protected-types`, which "no new endpoint" under Approaches did not
    foresee. The condition runs for every visible page, and without the endpoint it had to look up each page, also on
    sites without any protection rule. Measured with 40 children in view and no rule: 40 item requests before, none
    after. The condition reads the protected types from this answer and no longer asks for effective rules.

Also built, beyond the condition as described above: Umbraco keeps a menu once it is built, so the condition asks
again when the page is reloaded after publishing, when the children of a page are reloaded, and when the rules of the
type are saved. A publish by another user or in another tab does not update a menu that is already built.
