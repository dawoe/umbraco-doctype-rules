# Spec 5: Creation restrictions

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2 (foundation). Issue: #6.
Status: built; see [As built](#as-built).

## Intent

Some pages must exist once: one Home, one Settings page, one News overview per site, one Contact page per section. Today
an editor can create a second one and nothing stops them. This piece lets the person who builds the site say, on the
document type, how often a page of that type may exist and where. Umbraco then no longer offers the type in the
"create" dialog once the limit is reached, and the server refuses every other way of getting a second one.

## Goals

- One setting per document type: no restriction, once in the CMS, once under the same parent, once under an ancestor of
  chosen "boundary" document types.
- A type at its limit is not offered in the create dialog.
- Create, copy, move and restore from the recycle bin are refused on the server when they would exceed the limit, also
  for code that calls Umbraco's services directly.
- The only page of a restricted type can still be moved.
- No bypass: administrators are restricted like everyone else (overall design).

## Non-goals

- A maximum other than one ("at most three"). The setting is "once".
- Restrictions on media or member types, or on element types.
- Removing or flagging content that already exceeds a limit set later.
- Counting document blueprints.
- Preventing two editors from creating at the very same moment (see Known limits).
- Checking restricted pages that are carried along inside a moved or restored branch (see Known limits).

## Anti-goals

- A page of a type without a restriction is never refused or hidden from the create dialog by this piece.
- Media types and member types pass through the filter untouched.
- A failure in this piece must not make the create dialog empty for every type. See "When the rules cannot be read".

## Behaviour

"Page of type T" below means a document whose document type is T, not in the recycle bin. Published or not makes no
difference. A page with several languages counts once. Compositions and inheritance play no part: only the page's own
type counts.

| Mode | A new page of type T under parent P is allowed when |
|---|---|
| No restriction | always |
| Once in CMS | no page of type T exists anywhere in the content tree |
| Once under parent | no page of type T exists among the children of P (at the root: among the root pages) |
| Once under ancestor | see below |

**Once under ancestor.** Take P and its ancestors, nearest first, and find the first one whose type is one of the
boundary types. Call it B. The new page is allowed when no page of type T exists anywhere below B. When neither P nor
any ancestor is of a boundary type, or the page is created at the root, the page is allowed. T may be one of its own
boundary types.

| Action | Checked as |
|---|---|
| Create (also from a blueprint) | a new page of type T under the chosen parent |
| Copy | a new page of the copied page's type under the target parent. Each copied descendant is checked the same way under its copied parent; a descendant that is refused is left out of the copy, with everything below it |
| Move | a new page under the target parent, where the page being moved and everything below it does not count |
| Restore from the recycle bin | a new page under the parent it is restored to |
| Move to the recycle bin, delete, sort, publish, unpublish, save of an existing page | not checked |

Content that already exceeds a limit when the rule is switched on stays as it is. Nothing is removed, hidden or
reported; the type is simply not offered any more where the limit is reached or exceeded.

### What the editor sees

- **Create dialog:** the type is missing where it is at its limit. When no type is left, Umbraco shows its own empty
  dialog.
- **Create, copy, move or restore through the backoffice that exceeds the limit:** Umbraco refuses it before the
  package's own handler runs. The server answers "Operation not permitted", and the package cannot add its own text.
  For a duplicate or move of one page Umbraco switches its error notification off, so the editor sees **no message at
  all**. Restore, and duplicate or move of several selected pages, show Umbraco's general text. Create is not reached:
  the type is not offered.
- **The same through code that calls `IContentService`:** the operation is cancelled with the package's message (see
  Messages).

### When the rules cannot be read

If the creation restrictions cannot be loaded (database error, corrupt row), the filter passes every type through and
the handler refuses nothing. This is the opposite of the protection rules, on purpose: a duplicate page can be deleted,
a site where nobody can create anything cannot be worked with. A corrupt row leaves only that type unrestricted. The
failure is logged as an error on each failed read, as `ProtectedTypesProvider` does.

When the rules can be read but the pages cannot be counted, the filter lets that type through and logs an error; the
other types are decided as usual. When the parent or the moving page cannot be looked up, it lets every type through.
In the handler a failing count fails the operation, so a create, copy, move or restore is still checked.

## Approaches

1. **Content type filter plus notification handlers** (chosen; the short spec and the brief asked for it). Umbraco 17
   runs the registered `IContentTypeFilter`s for the create dialog and also inside `ContentEditingServiceBase` when it
   validates the parent on create, copy, move and restore (`TryGetAndValidateParentIdAsync`; present in 17.0.0). So the
   filter alone covers everything the backoffice and the Management API do. The handlers cover direct
   `IContentService` calls and the descendants of a copy.
2. **Notification handlers only, type hidden in the client.** No dependency on the filter, but the create dialog would
   need a client-side condition per type and the Management API would still list the type. Rejected: more code for a
   worse result.
3. **Filter only.** Rejected: code calling `IContentService` skips it, and so do the descendants of a copy.

**The move problem.** The filter is not told which page is moving, so it would count that page itself: the only "once
in CMS" page could never be moved. Two ways out were put to the product owner:

- The filter reads the moving page from the current request and leaves it out of the count (chosen).
- A restricted page cannot be moved where it would count itself. Rejected: editors would have to switch the rule off
  to move a page.

## Design

### Rules model

A new member on `DocumentRules` (Core), absent when there is no restriction:

```json
{ "document": { "creation": { "mode": "onceUnderAncestor", "boundaryTypes": ["<document type key>", "…"] } } }
```

- `mode`: `onceInCms`, `onceUnderParent` or `onceUnderAncestor`. "No restriction" is the member being absent; there is
  no `none` value.
- `boundaryTypes`: document type keys; present only with `onceUnderAncestor`.
- `DocumentRules.IsEmpty` must take the member into account, and it must be added to `DocumentRulesModel`,
  `RuleModelMapper` and `OptionalRulesDocumentFilter`'s list if that list needs it (CLAUDE.md, "Things that bite").
  The enum is written as the strings above in the stored JSON and in the API.

Validation on save, each with its own message, as the existing validating service does for other members:

- Unknown `mode`: rejected.
- `onceUnderAncestor` without at least one boundary type: rejected.
- `boundaryTypes` given with another mode: rejected.
- A boundary type that does not exist, or is an element type: rejected. Duplicates are removed silently.
- On an element type the whole document section is rejected already (foundation).

When a document type is deleted, its key is removed from the `boundaryTypes` of every other type (extend the existing
`ContentTypeDeletedHandler` clean-up). When that leaves a restriction without boundary types, the restriction is
removed and a warning is logged naming the type: a restriction without boundaries restricts nothing. The store needs a
way to go through every rule set for this. The notification comes after the commit, so a failure here is logged and not
thrown, like the existing clean-up. A boundary type that is later turned into an element type is left in the list: it
has no pages, so it marks nothing.

### Server

All new server code sits in a `Creation` folder in Core (contracts, decision, messages) and Infrastructure (provider,
query, filter, handler), mirroring `Protection`.

**Provider.** `ICreationRestrictionsProvider` gives the restrictions per document type key, from the rules store, with
the same caching and invalidation as `ProtectedTypesProvider`, including its start-up guard (the rules table may not
exist yet; then: no restrictions). A read failure gives "no restrictions" and a logged error.

**Count query.** `ICreationCountQuery`, built like `ProtectedContentQuery` on Umbraco's repositories and scopes. Umbraco's
own `Count`, `CountChildren` and `CountDescendants` cannot be used: they count the recycle bin too. It answers, always
for one document type and never counting trashed pages:

- how many pages of the type exist in the content tree;
- how many among the children of a parent (or at the root);
- how many below a given page;
- each of these optionally leaving out one page and everything below it (for a move).

It also finds the nearest page of a boundary type among a page and its ancestors (from the page's path). No indexes are
added: the tables are Umbraco's.

**Decision.** One plain class, `CreationDecision`, takes the restriction, the type, the target parent (or root) and the
optional page to leave out, and answers allowed or not with the reason. The parent is given by its integer id: for a
copied descendant the notification's `ParentKey` is still the key of the root target, only `ParentId` is right. The filter and the handler both use it, so they
cannot disagree. It is unit tested per mode with a fake query.

**Filter.** `CreationRestrictionFilter : IContentTypeFilter`, registered with `builder.ContentTypeFilters()`.

- `FilterAllowedAtRootAsync<TItem>`: removes the types the decision refuses at the root. Types without a restriction,
  which includes every media and member type, are returned untouched and in the same order.
- `FilterAllowedChildrenAsync`: the same for the given parent content key. With a null parent content key only "once
  in CMS" can be decided; the other two modes let the type through.
- No restrictions at all: return the input without a query.
- The page to leave out comes from `IMovingPageAccessor` (below).
- Umbraco's filter collection is a singleton that creates its filters once, so the filter and everything it depends on
  must be safe as singletons.

**The moving page.** `IMovingPageAccessor` (Core) answers the key of the page the current request is moving, or null.
The implementation lives in the BackOffice project, which references the Management API: it looks at the endpoint of
the current HTTP request, and when its controller is Umbraco's `MoveDocumentController` it returns the `id` route
value. It compares the controller type, not the address, so a renamed controller in a later Umbraco version breaks the
build instead of silently refusing moves. Without an HTTP request, or on any other endpoint, it answers null. Restore
needs no entry: a page in the recycle bin is not counted anyway.

**Handler.** `CreationNotificationHandler` enforces the decision where the filter does not reach:

- `ContentSavingNotification`: only pages that have no identity yet (new pages).
- `ContentCopyingNotification`: the copy's type under the notification's `ParentId`. Umbraco raises it for the copied
  page and for each descendant, and skips a cancelled descendant.
- `ContentMovingNotification`: each moved page under its new parent, leaving the page and its subtree out of the count.
  A restore from the recycle bin is such a move.

A refusal cancels with one message per notification (see Messages). Pages of types without a restriction cost no query.
`IContentService.Save` with several pages raises one notification for all of them, and cancelling it cancels them all:
when one new page in the batch is over the limit, or two new pages in it would share one limit, the whole batch is
refused.

### Messages

English, in the same resource the protection messages use. `{0}` is the document type's name.

| Mode | Message |
|---|---|
| Once in CMS | A page of type "{0}" already exists. Only one is allowed in the CMS. |
| Once under parent | A page of type "{0}" already exists here. Only one is allowed under the same parent. |
| Once under ancestor | A page of type "{0}" already exists in this part of the site. Only one is allowed there. |

### Backoffice client

A third control on the document type's Rules tab, registered as a `docTypeRulesDocumentEditor` after "Content editor"
(weight below 100): a box "Creation" with

- a dropdown "Allow this page" with the options "Without restriction", "Once in the CMS", "Once under the same parent",
  "Once under an ancestor";
- when "Once under an ancestor" is chosen, a document type picker (Umbraco's `umb-input-document-type` with
  `documentTypesOnly`, which must be set as a property, not an attribute) labelled "Boundary document types", with the description "The nearest page of one of these
  types above the new page marks the part of the site in which only one is allowed."

Choosing another mode clears the boundary types in the draft. Saving goes with the document type's Save button, like
every rule. Server validation messages show as the existing rule validation messages do. Reading and changing the
member goes through small plain functions with unit tests, as `display-members.ts` does. Nothing is added to the content
editor: the create dialog follows the server.

### Docs

README (new section, row removed from Planned rules, Clip and Discipline credited as inspiration), `docs/extending.md`
(the member and what is internal), CONTRIBUTING.md (limits), CLAUDE.md (status, folders, things that bite), and
`.github/scripts/check-package.ps1` with its tests for any new client chunk.

### Known limits

- **Two editors at the same moment** can each create the one allowed page. Nothing is locked. The next create is
  refused; someone deletes the extra page.
- **Pages carried along.** A move or restore checks the page that is moved, not restricted pages somewhere below it.
  Restoring a branch that holds the old Settings page after a new one was made gives two.
- **Umbraco's message, or none.** A refused duplicate or move of one page shows the editor nothing. Other refusals in
  the backoffice show Umbraco's generic "not permitted" text, because Umbraco asks the filter before any handler runs.
- **Existing excess** is left alone and not reported.
- **Create button of a list view.** Umbraco loads its list of types once, so after the only page is trashed there the
  type returns only when the list is opened again. The create dialog of the tree asks every time.
- **Move and duplicate dialogs** still offer every target; the refusal comes when the editor confirms.
- **A copy with a refused page below it** succeeds without that page and what is below it.
- **Move through code that uses Umbraco's `IContentEditingService`** outside a Management API request counts the moving
  page itself and can be refused. `IContentService.Move` is not affected.
- **Blueprints** are not counted, and a blueprint of a restricted type can always be made.
- **Start-up.** Until the rules can be read, nothing is restricted.

## Done when

- The setting saves with the document type and survives a reload, for each mode and with boundary types.
- A type at its limit is missing from the create dialog and comes back when the page goes to the recycle bin.
- Create, copy, move and restore over the limit are refused through the Management API and through `IContentService`.
- The only page of a "once in CMS" type can be moved in the backoffice.
- Media and member "create" lists are unchanged with restrictions present.
- Build with 0 warnings, all tests green, package check passes, docs updated.

## Tests

- **Unit (server):** `CreationDecision` for every row of the Behaviour table, root and non-root, with and without a
  page left out; validation rules; serializer round trip, absent when off, `IsEmpty`; mapper both ways.
- **Integration (Umbraco, SQLite):** the count query with trashed pages, unpublished pages, nested boundaries and a
  left-out subtree; the filter at the root and under a parent, with media types passing through; `ContentEditingService`
  create, copy, move, restore refused and allowed; `IContentService` save, copy (with a refused descendant), move and
  restore; the self-count on move; clean-up when a boundary type is deleted; the API: save, read back, each validation
  error, optional in the OpenAPI document; a read failure restricts nothing.
- **Moving page accessor:** a test through the real Management API move endpoint that moves the only "once in CMS"
  page.
- **Unit (client):** member functions, manifests, the control's mode change clearing boundary types.
- **E2E:** set each mode on the Rules tab and see it saved; type disappears from the create dialog after the first page
  and returns after trashing it; "once under parent" still offers the type under another parent; "once under ancestor"
  with a boundary type; moving the only page works; duplicating it is refused. The tests use the create
  dialog of the tree, not a list view's Create button. Absence in the create dialog is checked only after another type
  in the same dialog is visible.

## Left to the builder

- The names of the query's methods and whether the leave-out is a parameter or an overload.
- How the provider shares code with `ProtectedTypesProvider`.
- The layout of the dropdown and picker, following the other boxes on the tab.
- Whether the SQL Server run of the query tests needs anything beyond what the persistence tests already have.

## Inspiration

Clip.Umbraco (maximum item count per type) and DotSee.Discipline (node-count restriction).

## As built

Where the text above differs, this section and the code are right.

1. **A refused duplicate or move shows nothing.** The spec first said Umbraco shows its "not allowed" text. Umbraco's
   client passes `disableNotifications: true` for both. "What the editor sees" and "Known limits" are corrected. A
   message of the package there is a possible follow-up, for the product owner to decide.
2. **A new page saved with its new parent.** When code saves a page in one batch with its unsaved parent, only "once in
   CMS" is checked: the parent has no id yet.
3. **A failing count query** lets the type through in the filter, with a logged error, and fails the operation in the
   handler. The query looks keys up itself and not with `IIdKeyMap`, whose scope does not complete when a read fails: a
   move that went on after that was rolled back while Umbraco reported success.
4. **The stored and API shape.** `mode` is required inside `creation`. An empty `boundaryTypes` with another mode than
   `onceUnderAncestor` is accepted and dropped, not rejected. Unknown members inside `creation` are not kept.
5. **The messages** have their own class, `CreationMessages`, with the category of the protection messages.
6. **The moving page.** Infrastructure registers a default accessor that answers null; the BackOffice composer replaces
   it, whichever composer runs first.
7. **During start-up** a failed read of the rules is logged as a warning, as for the protection rules. The check for
   "still starting" moved to `RulesStartupState`, which both providers use.

Checked: unit and integration tests on SQLite, the integration tests of the count query, the filter and the handler on
SQL Server LocalDB too (by hand, not in CI), and browser tests on the test site (Umbraco 17.9) for the control, the
create dialog, a move and a refused duplicate. With the decision forced to "always allowed", four browser tests failed.

Not checked:

- Umbraco versions other than the test site's 17.9. The 17.4.2 source was read; its client was not run.
- A refused move and restore in a browser, the actions on several pages, and the message of a partial copy. What the
  editor sees there comes from the 17.4.2 source.
