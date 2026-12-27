# Spec 5a: Groundwork for the property rules

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2 (foundation).
Needed by: spec 6 (hide and read-only per user group), spec 7 (conditional display), spec 8 (conditional mandatory).
Status: built; see [As built](#as-built).

## Intent

Specs 6, 7 and 8 are built side by side. All three act on properties in the content editor, on pages and inside
blocks, and two of them hide properties through the same Umbraco guard. Without a shared base each would build its own
way to reach a block, its own guard bookkeeping and its own answer to "may this property be hidden at all", and the
three would collide on merge. This piece builds that base once. It ships no rule and changes nothing an editor sees.

## Goals

- One context per block that gives the effective rules of the block's content and settings element types.
- One class that puts "not permitted" rules on Umbraco's property guards for a feature and keeps them there.
- One answer, on the server and in the document type editor, to "can this property be hidden".
- The effective rules carry the rules of tabs and groups of compositions, and say which properties cannot be hidden.
- Rule warnings: computed on the server, returned with the rules, shown in the Rules views.
- A place on the document type's Rules tab for a control that also applies to element types.
- What the two parallel builders both need in the document type editor: the "not available" text, the live "is this
  property mandatory" state, and rules that keep pointing at the right property when keys change.
- The order in which specs 6, 7 and 8 are built and merged.

## Non-goals

- Any rule member, any control with a setting, any enforcement. Those are specs 6, 7 and 8.
- New members on `DocTypeRules.EffectiveRulesContext`. Its members stay (`rules`, `loadFailed`, `onApply`,
  `forContentType`); what `rules` holds changes as described under "Effective rules", and `docs/extending.md` says so.

## Anti-goals

- A page whose properties stay blank because the package's request failed or never answered.
- A second place where Umbraco's guards are touched. After this piece, only the applier does that.

## Approaches

1. **Shared groundwork first (chosen).** One small pull request, then the three features in parallel on top of it.
   Costs one extra merge before anything visible ships.
2. **Let spec 6 build it.** Spec 7 then waits for spec 6 or builds a copy; either removes the gain of working side by
   side.
3. **Each feature on its own.** Three block contexts and three guard bookkeepers, merged afterwards. Rejected.

## Design

### Effective rules (server)

`GET /effective` keeps its outer shape and changes in two ways per document type:

- `containers` also holds the container rules of every composition, keyed by container key. Today it holds only the
  type's own, and `docs/extending.md` says so; that line changes.
- `properties[key].canHide` is `false` when the property is mandatory in Umbraco's own settings. It is left out
  otherwise, so a property without rules that is mandatory now has an entry with only `canHide`. Specs 6 and 7 never
  hide a property with `canHide: false` (see below).

Today the effective rules reuse the stored classes (`EffectiveRules` holds `PropertyRules`, and `PropertyRulesModel`
serves both endpoints). That stops here: the effective rules get their own classes and API models
(`EffectivePropertyRules`, `EffectiveContainerRules` and their models), each with extension data so that unknown
members of a stored section still pass through. Members that exist only in the effective rules (`canHide`, and
`hidden` and `readOnly` of spec 6) then never appear in `GET`/`PUT /document-type/{key}`, and stored members a
feature replaces (the group lists of spec 6) never reach the content editor. The names `canHide`, `hidden`,
`readOnly`, `hideForGroups`, `readOnlyForGroups`, `showWhen` and `mandatoryWhen` are reserved for the package.

The endpoint is the place where a feature turns stored rules into what the current user gets. `DocTypeRulesService`
gets one internal extension point for that: `IEffectiveRulesContributor`, with
`void Apply(EffectiveRules effective, EffectiveRulesContext context)`, where the context gives the current user's
group aliases and the content type with its compositions. Contributors are registered in DI and run in registration
order. Spec 6 adds one that replaces group lists with `hidden` and `readOnly`; specs 7 and 8 each
add one (see [As built](#as-built), 1). The interface is internal: it is not part of the public contract.

### Rule warnings

The foundation has a `RuleWarning(Code, Message, PropertyKey)` that nothing fills and nothing shows. This piece
finishes it, so that the parallel builders only add codes.

- `RuleWarning` gets an optional `ContainerKey`.
- `IRuleWarningProvider` (internal, registered in DI): `IEnumerable<RuleWarning> GetWarnings(DocTypeRuleSet rules,
  IContentType contentType)`. `GET` and `PUT /document-type/{key}` return the warnings of all providers with the
  rules.
- The property Rules view shows the warnings of its property above the controls, the document type's Rules tab those
  of the type and of its tabs and groups. After a save they are replaced by the ones the `PUT` returned.
- This piece ships no provider; a test registers one.

### Which properties can be hidden **(my call)**

A property that is mandatory cannot be hidden by any rule of this package, as the overall design says. Umbraco
refuses to publish a page with an empty mandatory property, and the editor could not see the field that stops them.

A property with a validation pattern can be hidden (decided by the product owner): Umbraco skips the pattern for an
empty value, so "show the email field when the toggle is on" works. The known limit: a hidden field that holds a
value that breaks its pattern stops publishing without a visible field.

- In the document type editor a hide setting on a mandatory property is disabled, with the text "Not available for a
  mandatory property." The text and the element that shows it are built here (`doc-type-rules-not-available`), and so
  is `observePropertyMandatory`, which gives the live state of the mandatory switch in the open property settings
  (from `UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT`, before the document type is saved).
- Saving the rules is not refused when such a setting is already stored (the property may have become mandatory
  later, and the rules save comes after the document type is saved). The rule is ignored in the content editor. The
  feature that owns the rule adds the warning "This rule is ignored: the property is mandatory." through its warning
  provider.
- One function decides, `canHide(propertyType)` in the client and `HideEligibility.CanHide(IPropertyType)` on the
  server, each with the same table of test cases. Spec 8 extends both for a property with a conditional mandatory
  rule.
- A tab or group can be hidden only when every property in it can be.

### Rules that point at a property

Specs 7 and 8 store the key of a trigger property inside a rule. In the document type editor a property that is not
saved yet has a temporary key, and `RulesDraft.rekey` moves a property's own rules to its final key by alias. It does
not know about keys inside rules. This piece gives `RulesDraft` a list of key references: a feature registers
`(section) => string[]` to read and `(section, map) => section` to rewrite the property keys its rules hold, and
`rekey` applies the same old-to-new map to them. Container rules need nothing: Umbraco keeps the container key the
client generated.

### Block rules context (client)

A `workspaceContext` with the condition `Umb.Condition.WorkspaceAlias` matching Umbraco's block workspace alias,
alias `DocTypeRules.WorkspaceContext.BlockRules`. Umbraco creates the block workspace for a block edited in a dialog
and for a block edited inline in a block list, block grid or single block, so one registration covers both. Umbraco's
own property permissions use the same hook.

It consumes Umbraco's block workspace context and the package's effective rules context, and for each of the two
element managers (`content`, `settings`):

- observes the manager's `contentTypeId`,
- asks `forContentType` for that element type's effective rules,
- drops an answer that arrives after the element type changed or the context was destroyed,
- calls the registered `onApply(target, rules)` callbacks, where `target` gives the manager's `propertyViewGuard`,
  `propertyWriteGuard`, `structure`, `validation` and a way to read and observe a property value by alias. For a
  page the validation context comes from `UMB_VALIDATION_CONTEXT` (the workspace's own field is protected).

The same `target` shape is offered for the document workspace by the effective rules context, so a feature writes its
logic once and gets it called for a page and for each block part.

A block outside a document (a block in a media item or a member) has no effective rules context above it. The block
rules context then calls no callback; it still holds the block's properties while the structure loads (see below).

### The applier (client)

`PropertyRuleApplier` is the only class that touches Umbraco's property guards and content type structure. A feature
gives it a name and a list of decisions; it does the rest.

- `set(feature, decisions)` where a decision is `{ propertyKey, culture?, view?: false, write?: false }`. The applier
  adds `permitted: false` rules with the unique `DocTypeRules.<feature>.<propertyKey>[.<culture>]`, removes the rules
  of that feature that are no longer in the list, and never adds a `permitted: true` rule. Umbraco's own permissions
  and the other features keep working: a deny from anyone wins.
- A decision for a property with `canHide: false` is not applied as a view rule.
- Umbraco's `resetState` clears the guards when another document loads; the applier applies again from `onApply`.
- When a property becomes hidden, the applier removes the `client` validation messages at that property's path from
  the target's validation context (`removeMessagesByTypeAndPath`). It leaves `server` messages alone.
- `removeContainers(feature, containerKeys)` for spec 6, described there. It lives here so that one class owns the
  structure.

### Wait, then show **(my call, follows the choice made for the preview button)**

Hidden properties must not flash. While the effective rules of a document type are loading for the first time, the
applier holds one deny rule on the view guard without a property (it matches every property), unique
`DocTypeRules.Loading`. It is removed when the rules arrive, when loading fails, and at the latest after 3 seconds.
So a failing or slow request shows every property, never a blank page. Rules that arrive after the 3 seconds are
still applied. Rules are cached per document type while the content editor stays open, so only the first page of a
type waits. The same holds for each block part.

`onApply` is not called while there are no rules and not when loading fails, so the applier also observes `rules`
and `loadFailed` of the effective rules context to know when to let go.

To keep the wait short, the effective rules context starts its request as soon as the workspace knows the document
type (the structure's owner content type), not when the document's data arrives. Umbraco keeps the workspace when
another document opens, so the owner type is used only when it belongs to the workspace's current document; the
existing check on the document's data stays as the fallback.

Umbraco issue 21253 says a guard rule added the moment a workspace context appears can be missed. The browser tests
of spec 6 cover a hidden property on first load; if the rule is missed there, the builder adds the loading rule after
the first structure emission instead.

### Controls on the Rules tab of an element type

A type opened as an element type has no Rules tab today: the tab has the condition
`DocTypeRules.Condition.NotElementType`, and it shows a text only when a type is turned into an element type while it
is open. Spec 6 needs a control on that tab that applies to element types too (tabs and groups).

- The manifest type `docTypeRulesDocumentEditor` gets an optional `meta.forElementTypes: true`. Default is `false`, so
  existing controls behave as before.
- The tab's condition becomes: not an element type, or at least one registered control has `forElementTypes`. It
  still latches (a workspace view condition must never be revoked).
- For an element type the tab renders only the controls with `forElementTypes`, and the text when there are none.
- With no such control registered, as in this piece, element types behave as today.
- `docs/extending.md` documents the member and the changed condition.

### Build order

1. This piece, merged first.
2. Specs 6 and 7 in parallel, each from `main` after step 1.
3. Spec 8 after spec 7's condition model and evaluator are on `main`.

Files all three touch (`PropertyRules`, its API model and mapper, `en.ts`, the package check, README, `CLAUDE.md`,
`docs/extending.md`, the generated client): each feature adds its own members and lines and never reorders. The second
pull request to merge rebases and regenerates the client.

## Known limits

- In a block grid with inline editing, Umbraco renders the first property of a block itself, outside the guards. A
  rule cannot hide it or make it read-only there. It applies in the block's dialog.
- A block in the rich text editor has no inline editor; rules apply in its dialog.
- Document blueprints have no effective rules context: rules do not apply in the blueprint editor.

## Hiding inside blocks: an Umbraco defect and its workaround

Settled by the first task of this piece, in a browser on Umbraco 17.9.0, and decided by the product owner: hiding
inside blocks is built with the workaround below.

**The defect.** Umbraco's property list of a block (`block-workspace-view-edit-properties.element.ts`) adds a property
again on every pass over the structure, and a "not permitted" answer of the view guard removes one copy. An element
type with a composition gets two passes, and then a property never hides: seen for a block that was just added
inline, and for existing blocks, inline and in a dialog, when the composition arrives late. With one pass the
property follows every time. The same code is in 17.0.2, 17.4.2, 18.3.0 and 19.0.0 (read, not run). The write guard
(read-only) is not affected.

**The workaround**, part of the block rules context, with supported methods only:

- **Hold.** As soon as the context has the block workspace, it puts one "not permitted" rule without a property
  (`DocTypeRules.BlockStructure`) on the view guard of the content part and of the settings part, and removes it one
  task after `structure.whenLoaded()` of that part has settled, also when it rejects. A pass under a deny adds no
  copy, so afterwards every property has exactly one. The hold is separate from the loading rule and has its own
  limit of 10 seconds (`BLOCK_STRUCTURE_WAIT_LIMIT_MS`): when a composition fails to load, `whenLoaded()` never
  settles, and without a limit the block would show no properties for as long as it is open. After the limit the block
  shows what it has, and a structure that still arrives is repaired. The hold is there on every page, also without
  rules.
- **Not lazy.** The manifest of the block rules context gives the class itself, loaded with the entry bundle. With a
  lazy import the context of the first block arrives after Umbraco's list has already run. The effective rules context
  of the page is registered the same way.
- **Repair.** When the part's content types change after loading (spec 6 removes a tab or group), or the variant of
  the block changes (Umbraco's list then runs again too), the context holds again, for at most the same 10 seconds,
  makes Umbraco's list run once per property while held (it changes and restores each property's description with
  `structure.updateProperty`, in memory only), and releases.

**It relies on** the context existing before the list's first pass, which Umbraco does not promise, so the browser
tests of this piece are the check for every Umbraco version: the three situations above, the two that work without
it, the settings part and a block grid block in a dialog, each with a rule switched on and off five times and with a
rule present from the start. If Umbraco fixes the list, the hold does no harm.

**Known limits** (also in "Known limits" of specs 6 and 7):

- A block shows no properties until its structure has loaded, or for 10 seconds when a part of it fails to load.
- When a composition fails to load, every change of the block's language hides its properties for 10 seconds again.
- With a structure that takes longer than 10 seconds, a hidden property can show until the structure arrives.
- An inline block that was dragged no longer follows a rule that changes: what was hidden stays hidden. Umbraco
  destroys the contexts of the moved block (`umbDestroyOnDisconnect` on the block list entry) and nothing creates them
  again. Leaving the Content tab and coming back helps; closing and opening the block does not. Seen on 17.9.0; a
  `test.fixme` in `property-rules.spec.ts` describes it.
- An inline block that is dragged while a hold is in place stays without properties until the editor leaves the Content
  tab and comes back: the context that would release the hold is gone.
- The repair recreates the fields of the block; a field that has the focus loses it.
- The repair's `updateProperty` also marks the element type as edited in that block's own structure manager. That open
  block no longer takes store updates for the type until it is reopened.

The browser tests also cover the single block, a rich text block in its dialog and a page that varies by language.

## Done when

- A test feature registered in a unit test gets `onApply` for a page and for both parts of a block, with the element
  type's rules.
- A deny decision hides a property and survives opening another document in the same workspace.
- With the effective request held open, properties appear after 3 seconds; with a failing request, at once.
- `GET /effective` returns a composition's container rules and `canHide: false` for a mandatory property, and
  `GET /document-type/{key}` returns neither `canHide` nor anything else that is not stored.
- A warning from a test provider shows in the property Rules view and on the Rules tab, and is replaced after a save.
- A rule that holds the key of an unsaved property still points at it after the document type is saved.
- The block risk above has an answer from a browser.
- No rule ships: the content editor behaves as before for every existing page.

## Tests

- Vitest: applier (add, replace, remove per feature; never `permitted: true`; `canHide`; message clearing; loading rule
  and its ways out, late rules), block rules context with mocked Umbraco contexts (stale answers, both parts, no
  context above), `canHide` table, key references in `rekey`, the warnings display, the Rules tab condition for
  element types.
- NUnit: `HideEligibility` with the same table, contributors run in order, composition containers in the effective
  rules, warning providers.
- Integration: `GET /effective` for a type with a composition that has a container rule and a mandatory property;
  stored and effective models do not leak into each other; warnings on `GET` and `PUT`.
- Browser: one test with the test-only marker control in `App_Plugins/DocTypeRulesE2E` that hides a property on a page,
  in a block dialog and in an inline block list item, on first load; and the on/off test of the block risk.

## Left to the builder

- Whether `target` is a class or an interface with two implementations.
- The exact name of the callback registration on the block rules context, as long as it mirrors `onApply`.
- Where the 3 seconds live as a constant.

## Corrections from planning

Found against the code while the implementation plan was written; the plan follows these, not the text above.

- A contributor also gets the merged stored sections in its context: once a feature types its members on
  `PropertyRules`, the effective classes no longer carry them.
- The early start cannot check that the structure's owner type belongs to the current document (the type has no
  document identity). It is used only while the workspace has no document data. A late load of the previous page can
  briefly use its type until the data arrives.
- The applier does not observe `rules` and `loadFailed` itself. The effective rules context tells it when to hold and
  when to release, after the callbacks have run, so nothing flashes in between.
- `RulesDraft` knows the aliases of edited properties only. For key references it remembers the alias of every
  property, so a trigger without rules of its own is followed too.
- Warnings are also refreshed after a document type save without rule changes: they depend on the document type too. The
  client sends one `GET` and takes only the warnings. It does not for a save in another workspace (that reloads the
  rules anyway) or in a dialog, which closes on save.
- `RulesDraft` forgets the alias of a property that is gone after a save, so a reference to a deleted property does not
  move to an unrelated one that takes the alias later.
- `onApply` callbacks get `(rules, target)`: the one-argument form is public contract and keeps working.
- `removeContainers` is reserved in the applier and built by spec 6.
- The block rules context has the alias `DocTypeRules.BlockRulesContext`.
- A stored member named `canHide`, `hidden` or `readOnly` is dropped on save and ignored in the effective rules.

## As built

Where the text above differs, this section and the code are right.

1. **Spec 7 needs a contributor too.** A member typed on `PropertyRules` is no longer an unknown member, so it does not
   pass through to the effective rules. A contributor copies it to a member of `EffectivePropertyRules`, which also
   goes in the API model and the mapper. The same goes for every typed member of a property or container section.
2. **The wait is visible on every page.** The effective rules context holds the properties until the first answer for a
   document type, also when the type turns out to have no rules. Nothing else about existing pages changes.
3. **The wait covers callbacks that are registered when the rules arrive.** A feature context that is loaded lazily
   registers later and its properties flash. Register it with the class itself.
4. **`onApply` can run before the document's data is there**, because the request starts with the structure's owner
   type. A feature observes values and does not read them once.
5. **A feature name** has no dot, is not empty and is not `Loading`; the applier throws otherwise. So the uniques of two
   features cannot overlap.
6. **The tab condition counts registered controls**, not permitted ones: with a control for element types whose own
   conditions are false, the tab is there and says that there are no rules. A control for element types writes
   container or property rules only; document rules of an element type are cleared before the save.
7. **A `PUT` asks the warning providers twice.** A provider that throws is logged and loses all its warnings.
8. **The OpenAPI document** makes members of the property and container models optional when they are left out by
   default, but nothing proves it until a feature adds such a member. The first one asserts it.
