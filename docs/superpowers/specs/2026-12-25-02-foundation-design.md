# Spec 2: Foundation (storage, API, document type editor, effective rules)

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 1. Status: ready to plan after
spec 1.

## Intent

Build everything the feature specs share, so that each of them only adds its rule's fields, its UI controls and its
enforcement. After this spec a developer can open a document type, see an (empty) "Rules" tab and an (empty) rules
view on a property, and saving the document type saves the package's rules record.

To prove the whole path without waiting for a feature, this spec ships one trivial internal marker in the rules
document (for example a `schemaVersion` only) and tests the round trip with it. It adds no user-facing rule.

## Done when

- Rules for a document type are stored, read and written through the package's API on SQLite and SQL Server.
- Creating or updating a document type in the backoffice saves its rules with the same Save click (button and
  Ctrl+S); a rejected create or update saves nothing; a failed rules save shows an error and is retried by the next
  save.
- Deleting a document type or a property removes its rules. Making a type an element type removes its document-level
  rules.
- The effective-rules endpoint returns merged rules for a document type for the current user.
- Feature specs can add a rule by adding: fields to the rules model, a UI element to one of the two rules views, and
  enforcement. No changes to the save path.

## Storage

Table `docTypeRules` (final name is the builder's): `documentTypeKey` (primary key, so a row has the same identity in every environment), `schemaVersion`, `rules` (JSON text),
`updated`. EF Core `DbContext` in Infrastructure, migrations per provider, applied at startup through Umbraco's
migration pipeline as the reference does. The JSON document has a document-level section and a section per property
type key, plus a section per tab/group key if spec 6 needs it. Unknown sections are preserved on read and write so an
older build does not destroy newer data.

Rules follow the composition and reference decisions in the overall design: property rules live on the owning type;
user groups by alias; document types by key.

## Server

- `IDocTypeRulesService` (internal): get, save and delete by document type key; get effective rules for a document
  type (own rules plus property rules of all compositions) and, given a user, resolve group lists to booleans.
- Cache per document type, invalidated on every server through a cache refresher. A change to a type invalidates the
  types that compose it.
- Notification handlers: `ContentTypeDeletedNotification` removes the row; `ContentTypeSavedNotification` prunes rules
  of removed properties and tabs/groups and drops document-level rules for element types.
- Validation on save: the document type exists; referenced properties belong to the type; each feature spec adds its
  own validation. Unknown user groups and document types are accepted and reported as warnings.

### Management API

Own controllers and OpenAPI document in the BackOffice project, backoffice authentication.

- `GET /document-type/{key}`: the stored rules plus warnings. Requires access to the Settings section (same access as
  editing document types).
- `PUT /document-type/{key}`: replace the stored rules. Same access. Returns 404 when the document type does not
  exist, which is how a client bug that saves too early would show.
- `GET /document-type/{key}/effective`: effective rules for the current user. Requires access to the Content section.
  Also accepts several keys in one call, because a document with blocks needs the rules of every element type it
  uses.

## Backoffice client

- Generated API client from the package's OpenAPI document, as in the reference.
- **Rules workspace context** (`workspaceContext` on `Umb.Workspace.DocumentType`): loads the rules when the workspace
  has a unique and is not new, holds the draft, exposes it to the views, and saves it. Save triggers, proven by the
  spike: `isNew` going `true` to `false` (create), and `UmbEntityUpdatedEvent` on `UMB_ACTION_EVENT_CONTEXT` for the
  workspace's unique (update). It saves only when the draft differs from what was loaded. On failure it raises a
  danger notification and keeps the draft dirty.
- **"Rules" workspace view** on the document type workspace: a container that feature specs fill. Hidden for element
  types on Umbraco 17.
- **Property rules view** on `Umb.Workspace.PropertyType`: a container that feature specs fill. Edits go to the rules
  workspace context of the surrounding document type workspace, keyed by the property's unique, and are only persisted
  by the document type save.
- **Effective rules context** (`workspaceContext` on the document workspace): loads effective rules for the document's
  type, exposes them to feature code, and re-applies them after the workspace resets its state. Feature specs add the
  block equivalents.
- Texts in English through Umbraco's localization, as in the reference.

### Known limits to handle

- Umbraco's "discard changes?" prompt only knows its own data. A change to rules alone must also make the document
  type count as changed, or the prompt will not appear and Save may be skipped. The builder must find a supported way
  to mark the workspace dirty, and if there is none, show the package's own unsaved-changes guard.
- An update that changes only rules still goes through the document type save, so both requests happen.

## Tests

- Unit: service, merge of compositions, group resolution, validation, pruning.
- Integration: storage on SQLite and SQL Server; API endpoints including access rules; pruning on document type and
  property deletion; composition invalidation.
- Client (Vitest): the workspace context's save triggers, no save on rejected save, retry after failure.
- E2E: create a document type, set the marker, save, reload and find it; update; rejected create (duplicate alias)
  saves nothing; Ctrl+S; rejected update.

## Left to the builder

Names, the JSON shape, endpoint paths, the cache refresher details, and how the two container views let features
register their controls (an internal extension type or a plain list of elements).

## Inspiration

None directly. The approach of adding rules to Umbraco's own guards and validation follows the examples in the Umbraco
source (`examples/manipulate-document-property-value-permissions`, `examples/custom-validation-workspace-context`).

## As built

Added after implementation; the text above is the design as it was. Where the implementation deliberately differs:

- `GET /effective` accepts at most 40 keys, so the URL stays within the limit of a default IIS. The client sends several requests for more.
- The controllers and API models are internal; a feature provider makes MVC find the controllers.
- `IDocTypeRulesService` has no delete by key. Saving an empty set deletes the record, and the deleted handler uses the store.
- Migrations run from a notification handler at runtime level `Run`, not as an Umbraco migration plan.
- The server caches only the stored record per document type (also that there is none). Effective rules are merged on each request, so a change to a type needs no invalidation of the types that compose it.
- The content editor keeps effective rules per document type while its workspace is open.
- An `UmbEntityUpdatedEvent` saves rules only when the workspace sent it itself; this uses the internal Umbraco field `_workspaceEventUnique`.
- There is no supported way to mark the document type workspace dirty, so the package has its own unsaved-changes guard.
- The "Rules" tab cannot be removed from an open workspace on Umbraco 17. Its condition latches: a type that becomes an element type keeps the tab, with a text, until it is opened again.
- The API client is generated with `@hey-api/openapi-ts` 0.85, the version `@umbraco-cms/backoffice` 17.0 peer-requires.
- The marker of the round trip is not a member of the rules model. It is a test-only extension in the test site.
- No warnings are produced yet, and group lists are not resolved to booleans; both come with the rules that need them.
