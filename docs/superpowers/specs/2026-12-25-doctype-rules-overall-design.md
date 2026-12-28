# Doctype Rules: overall design

Date: 2026-12-25. Status: draft, waiting for approval.

This is the umbrella design. It fixes what the package is, how the work is cut into specs and issues, and the
architecture every feature builds on. Each piece in "Work breakdown" gets its own spec and GitHub issue. Pieces 1 and 2
get full specs up front; the feature pieces get a short spec now and their detailed design when picked up.

Items marked **(decided)** were chosen by Dave in the brainstorm. Items marked **(my call)** were filled in by Claude
and are open to correction.

## Intent

Umbraco developers repeatedly need the same editor guardrails and solve them with a pile of small packages or custom
code. Doctype Rules (`Umbraco.Community.DocTypeRules`) puts them in one place: on the document type, where the
developer already defines structure. Rules are configured in the document type editor and saved with its normal Save
button.

It is for developers and site builders who configure document types. Editors only notice the effect: actions that are
not there, fields that appear when relevant.

## Goals

- Eight rule kinds, configured per document type or per property (see "Rules").
- Rules are saved by the document type Save button. No separate save buttons. **(decided)**
- Server-side enforcement for everything that protects content (protection, creation limits, conditional mandatory).
- Rules sync between environments with uSync and Umbraco Deploy, each as a separate NuGet package. **(decided)**
- Rules can be configured by an AI assistant through a companion MCP server. **(decided)**
- First release supports Umbraco 17 and contains pieces 1 to 12. Umbraco 18 and 19 follow as their own
  releases. **(decided)**

## Non-goals

- Access control. Hiding and read-only are a tidy-screen feature, applied in the backoffice only. A user calling the
  Management API directly can still read and change those values. The docs must say so. **(decided)**
- A bypass for administrators. The only way around a protection rule is to switch it off on the document
  type. **(decided)**
- Rules on media types or member types.
- Combining several conditions ("all of" / "any of") in the first version. The stored format allows it
  later. **(my call)**
- A public extension API for third-party rule kinds. Types stay `internal sealed` unless a spec shows a need. **(decided
  as a global rule)**

## Anti-goals

- A rule that silently does nothing. Where the backoffice cannot hide an action (bulk actions in list views), the
  server refuses with a clear message.
- A hidden property blocking publishing. Hidden properties are never treated as mandatory.
- Losing rules without the developer noticing when the document type saved but the rules did not.

## Rules

| Rule | Level | Backoffice | Server |
|---|---|---|---|
| Prevent unpublish | document type | hide actions | cancel notification |
| Prevent delete | document type | hide actions | cancel notification |
| Hide preview button | document type | hide action | none |
| Hide links box | document type | hide box | none |
| Creation restriction | document type | filtered "create" list | content type filter + notifications |
| Hide for user groups | property, tab/group | property view guard | none |
| Read-only for user groups | property | property write guard | none |
| Conditional display | property | property view guard | none (but see mandatory) |
| Conditional mandatory | property | validation message | publish-time check |

Behaviour decided in the brainstorm:

- **Protection.** "Prevent delete" also blocks moving to the recycle bin. A protected page also protects its ancestors
  from being trashed or deleted. "Prevent unpublish" also blocks trashing a published page. **(my call, not objected
  to)** No bypass for anyone. **(decided)**
- **Element types.** Document-type-level rules are not offered on element types. From Umbraco 18 the protection rules
  are offered on element types that can be used in the library. **(decided)**
- **Creation restriction** is one of: once in CMS, once under parent, once under ancestor. "Once under ancestor" takes
  one or more *boundary document types*; the package walks up to the nearest ancestor of a boundary type and allows the
  page only if no other page of the same type exists below it. No boundary ancestor found means allowed. **(decided)**
  Items in the recycle bin do not count, restore is blocked when it would exceed the limit, and copy and move are
  checked like create. **(my call, not objected to)**
- **User groups.** A rule lists the groups it applies to. If any of the user's groups is listed, the rule applies.
  Hidden beats read-only. **(decided)** Tabs and groups are hidden by removing them from the content editor's
  in-memory structure, the way Umbraco.Community.PropertyVisibility does; Umbraco has no guard for them. **(decided,
  see spec 6)**
- **Conditions** (shared by conditional display and conditional mandatory). A rule sits on the controlled property and
  points at one trigger property. Comparisons: equals, does not equal, is empty, is not empty, contains (for
  multi-value triggers). Triggers are compared as plain values (boolean, text, selected option); complex editors can
  only be tested for empty / not empty. The trigger must be on the same document type, compositions included, and vary
  the same way as the controlled property; a property that varies by language may also have a trigger that does not
  (added in spec 7). Hidden properties keep their value. **(my call, not objected to)** A mandatory property cannot
  be hidden; one with a validation pattern can. **(decided)**
- **Conditional mandatory** is only offered when the property is not already mandatory **(decided)** and is also checked
  on the server at publish. **(my call, not objected to)**
- **Hiding and mandatory.** Hiding happens only in the backoffice, while Umbraco validates mandatory properties on the
  server at publish. So hide-for-groups and conditional display are not offered on a property that is marked
  mandatory; the property-level rules view explains why. **(decided)** "Show when X, and require it then" is built by
  leaving the property non-mandatory and adding a conditional mandatory rule. A property can have both conditional
  display and conditional mandatory; the server check treats it as mandatory only when both conditions hold.
  Hide-for-groups is also not offered together with conditional mandatory, because the server check cannot know who
  the editor is (scheduled publishing has no user). Read-only for groups stays available on mandatory properties: the
  value is visible, and someone outside the group has to fill it. **(my call for the last three sentences)**
- **Blocks.** All property-level rules also work on element types used in Block List and Block Grid. Inside a block,
  the trigger must be another property of the same block. **(decided: blocks in; my call: same-block triggers)**

## Approaches for saving with the document type Save button

Umbraco 17 has no place to store extra data on a document type or property type, the backoffice whitelists the fields
it sends, and there is no save hook for packages. Three ways were considered:

- **A. Save from the backoffice right after the document type saves.** The package holds the edited rules in a
  workspace context and sends them to its own API when Umbraco reports success. Simple, one place for the logic. Two
  requests, so the second can fail on its own.
- **B. Stage first, commit on the server.** Send a draft before the save, promote it in `ContentTypeSavedNotification`.
  Cannot drift, but needs draft storage and clean-up and misuses the validation step.
- **C. Replace Umbraco's document type repository in the client.** Dropped: breaks with every Umbraco change.

**Chosen: A (decided), proven by a spike on Umbraco 17.4.2.** A `workspaceContext` extension conditioned on
`Umb.Workspace.DocumentType`:

- receives the workspace context as its second constructor argument, and can also consume `UMB_WORKSPACE_CONTEXT`;
- sees a **create** as `isNew` going from `true` to `false`. The same instance stays alive across the route change from
  `create/...` to `edit/{id}`, and the new document type's id is known before the save;
- sees an **update** as `UmbEntityUpdatedEvent` on `UMB_ACTION_EVENT_CONTEXT` for the workspace's unique;
- sees **nothing** when the server rejects a create (tested with a duplicate alias).

Not covered by the spike: a rejected update (by code reading, the event is dispatched only after the save succeeded),
saving with Ctrl+S, and Umbraco 18 and 19. Spec 2 must cover these with tests.

If the rules request fails after the document type saved, the backoffice shows an error notification that names the
rules as unsaved and keeps the edited rules in memory, so saving again retries them. **(my call)**

## Architecture

### Storage **(my call)**

One EF Core table, one row per document type: the document type key, a schema version, and all rules for that type
(document-level and per-property, keyed by property type key) as one JSON document. Providers for SQLite and SQL
Server, each with its own migrations, following the reference repo. Reasons: rules are always read and written per
document type, and one row is one clean artifact for uSync and Deploy.

**Compositions (my call).** A property-level rule is stored on the document type that owns the property. A rule on a
property of a composition is edited on the composition and applies on every type that uses it; a consuming type cannot
override it. Document-level rules apply only to the exact document type they are set on and are not inherited through
compositions. Changing a composition's rules invalidates the cached effective rules of every type that uses it.

**References (my call).** User groups are stored by alias, because group keys differ between environments and aliases
are what sync tools carry. Boundary document types are stored by key, which is stable across environments. A rule that
names a user group or document type that does not exist is ignored at runtime and shown as a warning in the document
type editor, so it does not fail silently.

The server removes a row when its document type is deleted, and drops rules for property types that no longer exist
when a document type is saved. When a type becomes an element type, document-level rules are dropped.

### Server

- A Management API for the package (own OpenAPI document, backoffice auth, Settings-section access for writes): get and
  put rules per document type, and a read endpoint that returns the *effective* rules for a document type for the
  current user (compositions merged, user groups already resolved to "hidden" / "read-only" per property), which is all
  the content editor needs.
- A rule service in front of storage with a cache that is invalidated across servers.
- Enforcement lives in the feature specs: notification handlers (`ContentUnpublishingNotification`,
  `ContentMovingToRecycleBinNotification`, `ContentDeletingNotification`, `ContentEmptyingRecycleBinNotification`,
  `ContentSavingNotification`, `ContentPublishingNotification`, `ContentCopyingNotification`,
  `ContentMovingNotification`) and an `IContentTypeFilter` registered with `builder.ContentTypeFilters()`.
  Known traps from the Umbraco source: recycle and delete notifications carry only the top item, so descendants need an
  explicit check; the content type filter is not told which item is moving and also serves media and member types;
  direct `IContentService` calls skip filters, so handlers are always needed as well.

### Backoffice client

TypeScript, Lit, Vite, Vitest, generated API client, as in the reference repo.

- **Document type editor:** a "Rules" workspace view on `Umb.Workspace.DocumentType` for document-level rules, a
  workspace view on `Umb.Workspace.PropertyType` for property-level rules, and the workspace context described above
  that holds the draft rules and saves them. Property type ids are generated in the client, so rules for a new property
  can be keyed before the first save.
- **Content editor:** a workspace context on the document workspace that loads the effective rules and applies them:
  `false` rules on `propertyViewGuard` and `propertyWriteGuard` (re-added after `resetState()`), messages on
  `UMB_VALIDATION_CONTEXT` for conditional mandatory, and the equivalent guards on block workspaces.
- **Hiding actions:** conditions appended to Umbraco's own manifests (`Umb.EntityAction.Document.Unpublish`,
  `Umb.Document.WorkspaceActionMenuItem.Unpublish`, `Umb.EntityAction.Document.RecycleBin.Trash`,
  `Umb.EntityAction.Document.Delete`, `Umb.WorkspaceAction.Document.SaveAndPreview`,
  `Umb.Document.WorkspaceActionMenuItem.SaveAndPreview`, `Umb.WorkspaceInfoApp.Document.Links`) using a custom
  condition, because the built-in content type conditions cannot negate.

### Solution layout **(decided: follow `C:\forks\umbraco-page-not-found-tracker`)**

`src/code/`: `Umbraco.Community.DocTypeRules` (entry package, the only packable project of the main package), `.Core`,
`.Infrastructure`, `.Persistence.Sqlite`, `.Persistence.SqlServer`, `.BackOffice`, `.BackOffice.Client`. Add-ons, each
its own NuGet package: `Umbraco.Community.DocTypeRules.uSync` and `Umbraco.Community.DocTypeRules.Deploy`. The MCP
server is a Node project in the same repo, built with `@umbraco-cms/mcp-server-sdk`.
`src/test/`: unit tests (NUnit, Moq), Umbraco integration tests on SQLite and SQL Server, Playwright E2E. `test-sites/`
holds a site per supported Umbraco major. Same `.editorconfig`, `stylecop.json`, central package management and lock
files as the reference.

### Branching, versioning, release

- **Trunk-based (decided).** `main` is the only long-lived branch and always targets the newest supported Umbraco
  major. Short-lived branches merge into `main` by pull request. An older major lives on `release/v17`,
  `release/v18`. **(decided)** Fixes are cherry-picked between lines. **(my call, as in the reference)**
- **Versioning from git (decided), with Nerdbank.GitVersioning (my call).** `version.json` sets major.minor; the patch
  comes from git height. The package major equals the Umbraco major (17.x for Umbraco 17), as in the reference. Builds
  of `main` between releases publish as prereleases on MyGet.
- **Workflows:** PR validation; a build on every push to `main` and `release/*`; a manually started release that
  builds, tests, packs, pushes to NuGet, tags the commit with the released version and creates a GitHub release with
  generated release notes. **(decided: tag and release notes)**

## Work breakdown

| # | Piece | Depends on | Spec now |
|---|---|---|---|
| 1 | Solution setup, CI, versioning, release | none | full |
| 2 | Foundation: storage, API, document type editor integration, effective rules for the content editor | 1 | full |
| 3 | Prevent unpublish / delete | 2 | short |
| 4 | Hide preview / links | 2 | short |
| 5 | Creation restrictions | 2 | short |
| 5a | Groundwork for the property rules (block rules, guard applier, warnings) | 2 | full |
| 6 | Hide and read-only per user group (properties, tabs/groups, blocks) | 2, 5a | full |
| 7 | Conditional display (including blocks); built | 2, 5a | full |
| 8 | Conditional mandatory (including blocks); built | 2, 5a, condition model from 7 | full |
| 9 | uSync add-on | 2 | short |
| 10 | Umbraco Deploy add-on | 2 | short |
| 11 | MCP server | 2 | short |
| 12 | Implementer documentation | grows with 3 to 11 | short |
| 13 | Umbraco 18 (adds library element types to 3) | first release | short |
| 14 | Umbraco 19 | 13 | short |

GitHub: one parent issue "Umbraco 17 release" with pieces 1 to 12 as sub-issues; 3 to 8 can be built side by side once
2 is merged. 13 and 14 are separate issues. Pieces 7 and 8 share the condition model, defined in the spec for 7.

## Rules for every piece **(decided)**

- Follow `.editorconfig` and StyleCop; SOLID, DRY, YAGNI.
- Check the local Umbraco sources (`C:\forks\Umbraco-CMS-release-17.4.2`, `-18.3.0`, `-19.0.0`) before decompiling or
  downloading.
- Unit tests for backend and client, Umbraco integration tests where possible, E2E tests.
- Database code uses EF Core with SQLite and SQL Server.
- Classes are `internal sealed` unless they must be public.
- Every change updates README, docs, CONTRIBUTING.md and CLAUDE.md where it affects them.
- The README credits the packages used as inspiration: Cogworks.ContentGuard / ContentLock, Content Protector,
  Our.Umbraco.NodeDefender, DotSee.Discipline, Clip.Umbraco, Umbraco.Community.AdminOnly,
  Our.Umbraco.ConditionalDisplayers. Each spec names the ones it drew on.

## Left to the builder

- Exact JSON shape of the rules document and its versioning scheme (spec 2).
- Names of endpoints, contexts, manifests and localization keys.
- How the "Rules" views are laid out, within Umbraco's own UI components.
- The cache invalidation mechanism (a cache refresher, as in the reference repo, is the expected choice).
- How the MCP server is published to end users; the Umbraco docs for custom MCP servers do not say (spec 11).
