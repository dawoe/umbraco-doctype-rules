# Spec 8: Conditional mandatory

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2,
[spec 5a](2026-12-27-05a-property-rules-groundwork-design.md) and the condition model and evaluator of
[spec 7](2026-12-25-07-conditional-display-design.md). Issue: #9.
Status: built; see [Corrections from planning](#corrections-from-planning) and [As built](#as-built).

## Intent

Some fields must be filled in only in some cases: a button text when "Show button" is on, a reason when the status is
"Rejected". Umbraco's mandatory is all or nothing. This piece lets the person who builds the site say, on a property
that is not mandatory, "mandatory when" another property of the same type has a certain value. Then it behaves like
Umbraco's own mandatory: a draft can always be saved, and the page cannot be published while the field is empty.

## Goals

- Per property: "Mandatory when" with the condition of spec 7.
- The field shows as mandatory in the editor while the condition holds, on pages and inside blocks.
- Publishing is refused on the server on every path: the backoffice, code that calls the content service, scheduled
  publishing and publish with descendants.
- Stored with the document type's own Save button.

## Non-goals

- A custom message per rule. Umbraco's text for a mandatory field is used.
- Refusing a save of a draft.
- Other conditional validation (pattern, length).
- Marking the field from the server for top-level properties: the browser does that (see Approaches).

## Anti-goals

- A page that can be published through code or a schedule while the backoffice would refuse it.
- An editor who is refused without seeing which field is the reason, in the normal case.
- A site that stops publishing anything because the rules cannot be read.

## Behaviour

- Offered only on a property that is not mandatory in Umbraco. A stored rule on a property that became mandatory is
  ignored (Umbraco's own mandatory applies) and shown as a warning.
- While the condition holds, the property is mandatory: it has the mandatory marker, an empty value gives Umbraco's
  "required" message, and publishing is refused. Saving a draft works.
- "Empty" is what the property's own editor calls empty for Umbraco's mandatory, not the evaluator's definition for
  triggers.
- With a "show only when" rule on the same property (spec 7): mandatory only while it is shown and its own condition
  holds.
- Not combinable with "hide for user groups" (spec 6): the hide rule is ignored and warned about. This piece adds
  that to spec 6's parts, because its rule arrives last (see "Hide for user groups" below).
- An unopened tab shows nothing until the editor tries to publish (decided by the product owner), like Umbraco's own
  mandatory. Then the publish is stopped, the tab gets its badge and the field its message.
- Per language: for a property that varies by language, the condition and the value are checked for each language
  being published, with the same rule Umbraco uses for when invariant properties are checked.
- Inside a block: the trigger is a property of the same block part; only blocks that are exposed for the language are
  checked, as Umbraco does.
- When the rules cannot be read, nothing is mandatory through this package, and an error is logged.

## Approaches

For the server check. The product owner chose the first.

1. **Extend Umbraco's property validation (chosen).** Decorate `IPropertyValidationService`. Every publish path calls
   its `IsPropertyDataValid(IContent, …)`, which sees the whole page; block editors call its `ValidatePropertyValue`
   for the properties inside blocks, which covers blocks inside blocks. Its members are the same in 17.0.0, 17.4.2
   and 17.9.0.
   The server marks fields inside blocks; top-level fields are marked by the browser. In Umbraco 18.3 one parameter
   type changes, so that branch needs a small change.
2. **A publishing notification handler only.** Lowest risk across versions, but the editor gets a message without a
   field, and the package walks block content itself.
3. **The first, plus a proxy around `IContentEditingService`** so that the server also marks top-level fields. That
   interface gains members within Umbraco 17 whose defaults throw, so a normal decorator breaks; a `DispatchProxy`
   would work but is unusual and can be displaced by another package.

## Design

### Rules model

`PropertyRules.mandatoryWhen`: a list of `RuleCondition`, exactly one item for now, same shape and same validation as
`showWhen` in spec 7, except: no cycle check (a mandatory rule hides nothing), and refused when the trigger is the
property itself. Added to `IsEmpty`, the API model and the mapper. Clean-up when the trigger property is removed and
key references for `mandatoryWhen[].trigger`, as in spec 7.

Warnings, through an `IRuleWarningProvider`: property is mandatory in Umbraco; comparison no longer allowed for the
trigger's kind; the trigger's variation no longer fits; a hide rule ignored because of this rule.

### Server

`ConditionalMandatoryValidationService : IPropertyValidationService` wraps Umbraco's implementation and forwards every
member.

- Registration: Umbraco registers the service with `AddUnique` as a singleton. The composer takes the existing
  service descriptor and registers a factory that creates the original with `ActivatorUtilities` and wraps it. The
  rules are resolved lazily on first use, because the rules service itself depends on Umbraco services. The service
  is synchronous: it reads the rules from the cached store, once per call, and treats the rules as absent while
  `RulesStartupState` says the site is starting (the rules table may not exist yet).
- `IsPropertyDataValid(IContent content, out IProperty[] invalidProperties, CultureImpact? impact)`: calls the
  original, then for each property of the content type (compositions included) with a `mandatoryWhen` rule, for each
  language the original would check for that property: reads the trigger with
  `GetValue(alias, culture, segment: null, published: false)` (culture `null` for an invariant trigger), evaluates the
  condition (and the property's `showWhen`, if any, unless that rule is ignored) with `ConditionEvaluator`, and when
  it holds asks whether the value is empty. An empty one is added to `invalidProperties` and the result is `false`.
  - "Empty" comes from the value editor's own required check: `RequiredValidator.ValidateRequired` exists on
    `DataValueEditor`, not on the `IDataValueEditor` interface, so the service casts, and for an editor that is not a
    `DataValueEditor` falls back to: `null`, white space, `[]` and `{}`.
  - The original does not call `ValidatePropertyValue` through the interface for the page's own properties, so the
    blocks directly in a block property of the page are not reached that way when publishing from code, on a schedule
    or with descendants. The decorator therefore also runs the block check below for every block property of the
    page here.
- `ValidatePropertyValue(IPropertyType propertyType, …)`: calls the original. When the property's editor is a block
  editor (block list, block grid, single block, rich text), it also runs the block check on the value. Umbraco's
  block validators call this method for every property inside a block, so blocks inside blocks are reached one level
  per call.
- The block check: for each exposed block, content and settings, by element type, it evaluates `mandatoryWhen` on the
  block's own values (stored shape) and returns a validation result at Umbraco's JSON path for that block value, so
  the backoffice marks the field in the block. For an invariant property it repeats Umbraco's rule for when those are
  checked (only with the default language).
  - A path that the original already returned an error for is skipped: Umbraco's controller throws on two errors with
    one path.
  - The index in the path counts exposed blocks, as Umbraco's own validator does.
- The service is shared with media and members. Only document types and element types have rules, so a block inside
  a media item or member is checked too. That is accepted and documented.
- Failure: an exception while reading the rules is logged and the original's answer is returned.

What the editor gets from the server alone: for a top-level field "Invalid document" without a field, for a field in
a block the marked field. The browser fills the gap.

### Content editor

`MandatoryWhenFeature`, registered on `onApply` for the page and each block part, evaluating like spec 7's feature.

- Marker and native behaviour: a `propertyContext` extension gives the feature each rendered property's
  `UMB_PROPERTY_CONTEXT`; while the condition holds it calls `setValidation` with mandatory on. Umbraco then shows the
  marker and the property editor validates as for its own mandatory. The extension lists `forPropertyEditorUis`; the
  list is built from the extension registry at start-up, so third-party editors are included.
  The list of editors follows the registry while the backoffice runs, so a package that registers later is included.
- Properties that are not rendered (another tab): nothing shows until the editor tries to publish. The feature
  registers a validator on the target's validation context; when Umbraco validates, it fails for every property
  whose condition holds and whose value is empty, and adds one message at that property's data path, with the
  package's own message type (the field binder ignores `client`, and `server` messages are cleared on every
  validation). The message is removed when the condition stops holding or the value is filled. With a message present
  Umbraco saves the draft, does not publish, and points at the tab.
- The structure of the document type in the workspace is not changed (`updateProperty` would mark the type as edited).

### Document type editor

Property Rules view: a box "Mandatory when", registered as `docTypeRulesPropertyEditor`, alias
`DocTypeRules.PropertyEditor.MandatoryWhen`, built from the same condition control as spec 7's box. Disabled, with
the text "Not available: the property is already mandatory.", when the property is mandatory. It follows the
mandatory switch in the open settings without a save (`observePropertyMandatory` of spec 5a).

### Hide for user groups

This piece changes three parts of spec 6, which was built before the rule existed:

- `HideEligibility.CanHide` and the client's `canHide` also say no for a property with a `mandatoryWhen` rule, so the
  effective rules never hide it and a tab or group that holds it is not hidden. Both look at the property type only
  today. Their signatures must change to see the rules, for a property and for a container, and so must every call,
  `DocTypeRulesService.Merge` included.
- The "Hide for user groups" picker of the property is disabled while the property has a "mandatory when" rule in the
  draft, with the text "Not available for a property with a 'mandatory when' rule."
- The warning for a stored hide rule that is ignored for this reason.

### Docs

README section "Conditional mandatory" with what is checked where and the limits. `docs/extending.md`: the member and
the warnings. `CLAUDE.md`: the decorator registration, the dictionary trap, the exposed-block index, the Umbraco 18
change, why `IContentEditingService` is not decorated. `CONTRIBUTING.md` as usual. Spec 13 (Umbraco 18) gets a line
for the changed parameter type.

### Known limits

- The server does not mark a top-level field; when the browser part is not running (a failed bundle, an API client),
  the refusal names no field.
- The default-value limit of spec 7: a toggle that is on by default on an old page reads on in the browser and empty
  on the server until the page is saved. The browser then marks the field while the server would allow publishing.
- A schedule can be set on a page that will fail the check; at the scheduled time Umbraco does not publish it, logs
  it and clears the schedule. This is Umbraco's behaviour for its own mandatory too.
- Publish with descendants reports a failing page without naming the property, as Umbraco does.
- A property editor that does not honour Umbraco's mandatory in the browser shows the marker but no message; the
  server still refuses.
- Blocks in media items and members are checked as well.
- Block limits of spec 5a apply to the marker.
- Document blueprints: nothing is marked in the blueprint editor; a blueprint is never published.

## Done when

- With the toggle on and the text empty, "Save and publish" saves the draft, does not publish, and marks the text
  field; with the toggle off it publishes.
- The same when the field is on another tab, and inside a block (dialog and inline).
- `IContentService.Publish` from code, a scheduled publish and a publish with descendants do not publish that page.
- In two languages, only the language whose condition holds is refused.
- With unreadable rules, publishing works and an error is logged.
- Umbraco's own mandatory and validation behave as before for properties without the rule (the existing tests of
  Umbraco's behaviour in this repository stay green).

## Tests

- NUnit: the decorator with a mocked original (forwards everything, adds invalid properties, culture rules, show-when
  combination, failure), block walking (exposed only, content and settings, path, duplicate path skipped), validation
  and warnings.
- Integration: publish through `IContentPublishingService`, `IContentService.Publish`, scheduled publish, branch
  publish; a variant page; a block list and a block grid with a nested block; the validate endpoint's errors for a
  block field; the composer wraps the original whatever the composer order; a boot on an empty database.
- Vitest: the feature (marker on and off, message for an unrendered property, removal), the control's disabled state.
- Browser: the first three "Done when" lines, and the marker appearing while the editor switches the toggle.

## Left to the builder

- How the block value is read: Umbraco's public `BlockEditorValues` helpers or plain JSON, whichever gives the same
  exposed-block index as Umbraco's validator.
- Whether the validator for unrendered properties is needed for blocks in a dialog (they validate on submit).
- The name of the package's validation message type.

## Inspiration

Our.Umbraco.ConditionalDisplayers for the conditional idea; the validation is this package's own.

## Corrections from planning

Found while writing the [implementation plan](../plans/2026-12-28-conditional-mandatory.md). Where they differ from the
text above, these win.

1. **Server and browser read the resolved condition from the effective rules.** The spec has the decorator read the
   stored rules and the browser "evaluate like spec 7's feature". Spec 7 was built differently: a contributor resolves
   the condition (trigger alias, kind, variation) and leaves out a rule that must not apply. `mandatoryWhen` does the
   same, with the same class (`EffectiveCondition`). The decorator asks `IDocTypeRulesService.GetEffectiveAsync` (no
   user groups), so "the rule is ignored" has one answer for both sides.
2. **`HideEligibility.CanHide(property)` does not change; hiding for user groups gets its own check.** The spec makes
   `CanHide` say no for a property with `mandatoryWhen`. But `CanHide` also decides whether "show only when" applies
   (contributor, warning, and the `canHide` flag the applier obeys), and the spec wants both rules on one property
   ("mandatory only while it is shown"). So: "show only when" keeps asking `CanHide(property)`; hide for user groups
   asks the new `CanHideForGroups(property, rules)`, and the container check takes the rules. The effective `canHide`
   flag and `DocTypeRulesService.Merge` stay as they are: `canHide: false` still means "mandatory in Umbraco".
3. **What "hidden" does to a conditionally mandatory property.** Hidden by its own "show only when": not mandatory, on
   the server and in the browser (same decision, shared cases). Hidden for a user group, or in a hidden tab or group:
   cannot happen, the hide rule is ignored and warned about. Hidden by another package's feature through the applier:
   still mandatory; documented as a limit. Read-only for a user group stays combinable, as it is with Umbraco's own
   mandatory.
4. **"Empty" is asked of Umbraco, not of `RequiredValidator`.** The decorator calls the wrapped service's
   `ValidatePropertyValue(IDataEditor, IDataType, value, isRequired: true, validationRegExp: null, …)` for a value the
   original found valid; any result means "empty". No cast to `DataValueEditor`, no own fallback definition.
5. **On the code and schedule paths the package walks blocks inside blocks itself.** The spec relies on Umbraco
   calling `ValidatePropertyValue` once per nested level. In `IsPropertyDataValid` Umbraco skips invariant properties
   inside blocks unless the default language is among the validated cultures (`PropertyValidationService.cs:83-90`;
   the context there is `Empty()`), so that call does not come. The walker therefore has two modes: with paths and one
   level (when Umbraco validates a block value through the interface), and recursive without paths (from
   `IsPropertyDataValid`).
6. **The browser's validator for properties that are not rendered is for pages only.** A field in a block is marked by
   the server's JSON path, as for Umbraco's own mandatory, also for a block that was never opened.
7. **Same save rules as `showWhen`, including what spec 7 built later:** exactly one condition; `isEmpty`/`isNotEmpty`
   refuse any value; a rule that no longer fits its trigger is ignored with a warning and blocks later saves of that
   type's rules until it is changed or removed; a rule on a property that became mandatory does not. No cycle check.
8. **Two more warnings than the spec lists** (`mandatoryWhen.triggerMissing`, `mandatoryWhen.invalid`), for the same
   reasons as spec 7.
9. **The "Show only when" box is refactored**, not copied: its element becomes a base class with two small subclasses,
   and its plain module moves to `src/conditions`.
10. **`DocTypeRulesWorkspaceContext` gets `changed`** (an observable that emits on every edit of the draft), so that
    the "Hide for user groups" picker and the "Tabs and groups" control follow a "mandatory when" rule made in another
    box. Additive; documented in `docs/extending.md`.
11. **Umbraco 18 needs more than one changed parameter type** (noted, not planned): `IsPropertyDataValid` takes
    `IPublishableContentBase`, `IsPropertyValid` is obsolete (removal in 20), and required-ness is decided per segment
    (`ShouldValidateAsRequired`).

## As built

Where the text above differs, this section and the code are right. The corrections from planning are built as written
there. Also different, or not said above:

1. **The default language is always judged with the values that do not vary.** `ContentService` passes "is mandatory"
   for "is default" when it validates a publish, so an empty invariant property could be published in a default language
   that is not marked as mandatory. The decorator asks for the default language itself.
2. **"Empty" leaves out what else is wrong with a value.** The decorator validates a value that Umbraco did not always
   validate, so a result could be about its length. Only results that go away when the value is not required count.
3. **A site without the rule pays nothing per page.** Whether any "mandatory when" is stored is kept per generation of
   the rules cache, as for the protected types.
4. **Blocks, more than planned:** settings of blocks in grid areas; a field that varies in a block on a page, or inside a
   block, that does not vary: there the value that the website shows is judged. An empty draft in a language that is not
   published refuses nothing.
5. **Refusals without a marked field.** Umbraco has no path for some of those fields. The refusal stays: publishing a
   page that the rule calls invalid would be worse. The cases are in CONTRIBUTING.md.
6. **When Umbraco reports only a message about the whole value,** such as too many blocks, no path is added, because
   Umbraco would then drop its own message.
7. **The validator in the browser also speaks for fields on the screen** whose editor says nothing about a missing value,
   such as tags and an upload field. It waits until all of Umbraco's validators had their turn.
8. **A message shows after a plain Save too.** The spec says "until the editor tries to publish"; Umbraco validates on
   both, and so do its own mandatory fields.
9. **When the condition stops, every message of Umbraco's editor and of the server on that field is removed,** whatever
   it says. A message that stays blocks the page, or keeps the dialog of a block open.
10. **On Umbraco 17.0.2** a field that varies by language on a tab that is not open gets no mark (read, not run).
11. **A toggle that is off** counts as filled for the publish, but the backoffice refuses it: in a block always, on a page
    when it is on the screen. Umbraco's own mandatory does the same.

The first two "Known limits" and the one about default values still hold. The one about a property editor that does not
honour mandatory is narrower on a page: when the editor takes part in Umbraco's validation at all (`checkValidity`),
the field shows the package's message.
