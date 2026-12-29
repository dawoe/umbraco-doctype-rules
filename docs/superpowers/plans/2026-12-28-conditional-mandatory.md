# Conditional Mandatory Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A property of a document type or element type that is not mandatory in Umbraco becomes mandatory while another property of the same type has a matching value ("Mandatory when"): the editor sees the marker and the message, and the server refuses to publish on every path, on pages, per language and inside blocks.

**Architecture:** The condition of conditional display (`RuleCondition`) is stored a second time, in `PropertyRules.mandatoryWhen`, and goes through the same validation, clean-up and key references. A contributor writes the *resolved* condition into the effective rules, and leaves it out when it must not apply; the browser and the server both read those effective rules, so they cannot disagree about which rule counts. One small decision ("is this property mandatory now": its `mandatoryWhen` holds and its `showWhen`, if any, holds) exists in C# and in TypeScript and is held equal by a second shared case table. On the server a decorator of Umbraco's `IPropertyValidationService` adds the check to every publish path and walks block values itself; in the browser a feature switches Umbraco's own mandatory on for the rendered property and adds a validation message for a property that is not rendered.

**Tech Stack:** .NET 10, Umbraco 17 (packages locked at 17.0.0), System.Text.Json, NUnit + Moq, Umbraco integration tests; TypeScript, Lit, Vitest (`@umbraco-cms/backoffice` 17.0.2); Playwright.

**Spec:** `docs/superpowers/specs/2026-12-25-08-conditional-mandatory-design.md`. Also read: `docs/superpowers/specs/2026-12-25-07-conditional-display-design.md` ("Corrections from planning" and "As built" win), `docs/superpowers/specs/2026-12-27-05a-property-rules-groundwork-design.md` (its last sections win), `docs/extending.md` ("Add a rule inside this package", "Conditions", "Rules on properties and blocks"), `CLAUDE.md` ("Things that bite").

## Global Constraints

- Tests first, in every task: write the test, see it fail, then the code. Unit tests for server and client, Umbraco integration tests where possible, Playwright for what the editor sees.
- `dotnet build` in `src` ends with 0 warnings. StyleCop and `src/.editorconfig` apply. Every C# file starts with the licence header (copy it from a neighbouring file). Classes are `internal sealed` or `internal static`; nothing in this plan must be public.
- The packages are locked at Umbraco 17.0.0 and the client builds against `@umbraco-cms/backoffice` 17.0.2: use nothing newer. A member read in the 17.4.2 source is proven by the build, not by the source. Read Umbraco's source in `C:\forks\Umbraco-CMS-release-17.4.2\Umbraco-CMS-release-17.4.2` before guessing; never search inside `node_modules` without a narrow path.
- A typed member added to `PropertyRules` also goes into `IsEmpty`, `PropertyRulesModel`, `RuleModelMapper`, and, when it is left out with `WhenWritingDefault`, the list in `OptionalRulesDocumentFilter`. The same for `EffectivePropertyRules` and its model.
- An effective rules contributor never changes the stored sections (`context.Properties`, `effective.Document`).
- Feature contexts of the content editor are registered with the class itself (`api: MyContext`), never with an import.
- This feature gives the applier (`PropertyRuleApplier`) nothing. If that changes, its feature name is `MandatoryWhen`: no dot, and not a dot-prefix of another feature's name.
- `src/api` is generated (`npm run generate-client`, test site running), never edited by hand.
- New manifest aliases start with `DocTypeRules.`.
- Stored comparisons and trigger kinds are those of conditional display, unchanged: `equals`, `notEquals`, `contains`, `notContains`, `isEmpty`, `isNotEmpty`; `boolean`, `text`, `number`, `list`, `other`.
- No bypass: the check has no user, no user group and no setting that switches it off.
- A case goes into a shared table (`src/test/condition-cases.json`, `src/test/mandatory-cases.json`) before either evaluator changes.
- README, `docs/extending.md`, `CONTRIBUTING.md` and `CLAUDE.md` are updated in this change (Task 10).
- Test site: `https://localhost:44401`. After a rebuild of the client, restart it before E2E. When it stops answering (GitHub issue 27): restart the site, remove the `DTR E2E` leftovers through the API, run again and report it. Never reset the database, never touch `test-sites/Website-V17/umbraco/Data`. Stop only processes you started.
- Never commit `.claude/`. One commit per task on `feature/9-conditional-mandatory`; do not push.

## Corrections to the spec, found while planning

Task 1 adds these to the spec as a section "Corrections from planning"; the plan follows them.

1. **Server and browser read the resolved condition from the effective rules.** The spec has the decorator read the stored rules and the browser "evaluate like spec 7's feature". Spec 7 was built differently: a contributor resolves the condition (trigger alias, kind, variation) and leaves out a rule that must not apply. `mandatoryWhen` does the same, with the same class (`EffectiveCondition`). The decorator asks `IDocTypeRulesService.GetEffectiveAsync` (no user groups), so "the rule is ignored" has one answer for both sides.
2. **`HideEligibility.CanHide(property)` does not change; hiding for user groups gets its own check.** The spec makes `CanHide` say no for a property with `mandatoryWhen`. But `CanHide` also decides whether "show only when" applies (contributor, warning, and the `canHide` flag the applier obeys), and the spec wants both rules on one property ("mandatory only while it is shown"). So: "show only when" keeps asking `CanHide(property)`; hide for user groups asks the new `CanHideForGroups(property, rules)`, and the container check takes the rules. The effective `canHide` flag and `DocTypeRulesService.Merge` stay as they are: `canHide: false` still means "mandatory in Umbraco".
3. **What "hidden" does to a conditionally mandatory property.** Hidden by its own "show only when": not mandatory, on the server and in the browser (same decision, shared cases). Hidden for a user group, or in a hidden tab or group: cannot happen, the hide rule is ignored and warned about. Hidden by another package's feature through the applier: still mandatory; documented as a limit. Read-only for a user group stays combinable, as it is with Umbraco's own mandatory.
4. **"Empty" is asked of Umbraco, not of `RequiredValidator`.** The decorator calls the wrapped service's `ValidatePropertyValue(IDataEditor, IDataType, value, isRequired: true, validationRegExp: null, …)` for a value the original found valid; any result means "empty". No cast to `DataValueEditor`, no own fallback definition.
5. **On the code and schedule paths the package walks blocks inside blocks itself.** The spec relies on Umbraco calling `ValidatePropertyValue` once per nested level. In `IsPropertyDataValid` Umbraco skips invariant properties inside blocks unless the default language is among the validated cultures (`PropertyValidationService.cs:83-90`; the context there is `Empty()`), so that call does not come. The walker therefore has two modes: with paths and one level (when Umbraco validates a block value through the interface), and recursive without paths (from `IsPropertyDataValid`).
6. **The browser's validator for properties that are not rendered is for pages only.** A field in a block is marked by the server's JSON path, as for Umbraco's own mandatory, also for a block that was never opened.
7. **Same save rules as `showWhen`, including what spec 7 built later:** exactly one condition; `isEmpty`/`isNotEmpty` refuse any value; a rule that no longer fits its trigger is ignored with a warning and blocks later saves of that type's rules until it is changed or removed; a rule on a property that became mandatory does not. No cycle check.
8. **Two more warnings than the spec lists** (`mandatoryWhen.triggerMissing`, `mandatoryWhen.invalid`), for the same reasons as spec 7.
9. **The "Show only when" box is refactored**, not copied: its element becomes a base class with two small subclasses, and its plain module moves to `src/conditions`.
10. **`DocTypeRulesWorkspaceContext` gets `changed`** (an observable that emits on every edit of the draft), so that the "Hide for user groups" picker and the "Tabs and groups" control follow a "mandatory when" rule made in another box. Additive; documented in `docs/extending.md`.
11. **Umbraco 18 needs more than one changed parameter type** (noted, not planned): `IsPropertyDataValid` takes `IPublishableContentBase`, `IsPropertyValid` is obsolete (removal in 20), and required-ness is decided per segment (`ShouldValidateAsRequired`).

## Review Focus

Each line has its test in the task named.

1. A property with the rule whose property editor is not installed, or whose data type is gone: the publish goes on as Umbraco decides, nothing throws (Task 4).
2. A block value the walker does not expect (not JSON, a block that is not in the layout, an element type that was deleted, a rich text value without blocks): never an exception, never a 500 (Task 5).
3. `IPropertyValidationService` registered by something else, as a type, a factory or an instance, before or after this package's composer ran its own registrations: the decorator wraps what is there and forwards all four members (Task 4).
4. A page that varies, publishing a language that has no value at all for trigger or property, with an invariant trigger: that language is judged on the invariant trigger and the missing value counts as empty (Tasks 3 and 4).
5. The editor opens another document in the same workspace, or the rules arrive after the property was rendered: no marker and no message of the previous document stays, and the marker appears without a reload (Task 8).

## File Structure

Server, `src/code`:

| File | Responsibility |
|---|---|
| `*.Core/Rules/PropertyRules.cs`, `EffectivePropertyRules.cs`, `HideEligibility.cs` | The stored and effective member; the check for hiding per user group. |
| `*.Core/Conditions/ConditionResolver.cs` | Stored conditions → resolved ones, or nothing. Extracted from `ShowWhenContributor`; both contributors use it. |
| `*.Core/Conditions/ConditionWarnings.cs` | The warning for a stored condition list. Extracted from `ShowWhenWarningProvider`. |
| `*.Core/Conditions/ConditionalMandatory.cs` | Is a property mandatory now. The C# half of the shared decision. |
| `*.Infrastructure/Mandatory/MandatoryWhenContributor.cs`, `MandatoryWhenWarningProvider.cs` | Effective rules and warnings. |
| `*.Infrastructure/Mandatory/ConditionalMandatoryRules.cs` | The rules the decorator needs, read synchronously, absent while starting or unreadable. |
| `*.Infrastructure/Mandatory/MandatoryValueCheck.cs` | "Is this value empty for this property", asked of the wrapped service. |
| `*.Infrastructure/Mandatory/BlockMandatoryWalker.cs` | Finds empty conditionally mandatory fields in a block value, with Umbraco's JSON paths. |
| `*.Infrastructure/Mandatory/ConditionalMandatoryValidationService.cs` | The decorator. |
| `*.Infrastructure/Mandatory/PropertyValidationDecoration.cs` | Replaces the service descriptor. |

Client, `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/src`:

| File | Responsibility |
|---|---|
| `conditions/condition-control.ts` | `show-when/show-when-control.ts`, moved; reads and writes a named member. |
| `conditions/condition-editor.element.ts` | The condition box as a base class. |
| `conditions/mandatory.ts` | The TypeScript half of the shared decision; the browser's "empty". |
| `mandatory-when/mandatory-when-editor.element.ts` | The "Mandatory when" box. |
| `mandatory-when/mandatory-when-feature.ts` | Plain class: effective rules + values + languages → what is mandatory now, and the messages. |
| `mandatory-when/mandatory-when.context.ts`, `mandatory-when.context-token.ts` | The two feature contexts (page, block). |
| `mandatory-when/mandatory-when-property.context.ts` | Per rendered property: switches Umbraco's mandatory on and off. |
| `mandatory-when/property-editor-uis.ts` | Keeps the `propertyContext` manifest's list of property editor UIs equal to the registry. |
| `mandatory-when/manifests.ts` | The control and the contexts. |

Tests: `src/test/mandatory-cases.json` (shared); NUnit in `*.Infrastructure.Tests/Mandatory` and `Conditions`; integration in `*.Integration.Tests/Mandatory`; Vitest next to each client file; Playwright in `tests/mandatory-when.spec.ts`.

---

### Task 1: `mandatoryWhen` stored, validated and cleaned up

**Files:**
- Modify: `docs/superpowers/specs/2026-12-25-08-conditional-mandatory-design.md` (status "approved, being built"; append "Corrections from planning" with the eleven points above)
- Modify: `*.Core/Rules/PropertyRules.cs`, `*.BackOffice/Models/PropertyRulesModel.cs`, `RuleModelMapper.cs`
- Modify: `*.Infrastructure/Rules/DocTypeRulesService.cs` (`Normalize`, `ValidateShowWhen` → `ValidateConditions`), `ContentTypeSavedHandler.cs` (`RemoveOrphanedConditions`)
- Test: `*.Infrastructure.Tests/Rules/RuleSetSerializerTests.cs`, `DocTypeRulesServiceTests.cs`, `ContentTypeHandlerTests.cs`, `*.BackOffice.Tests/RuleModelMapperTests.cs`

**Interfaces — Produces:**

```csharp
// PropertyRules and PropertyRulesModel, next to ShowWhen:
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public List<RuleCondition>? MandatoryWhen { get; set; }      // List<RuleConditionModel>? on the model
// PropertyRules.IsEmpty: … && this.MandatoryWhen is null
```

Decisions:

- `Normalize`: the line of `ShowWhen`, also for `MandatoryWhen` (no `null` entries, an empty list is no rule).
- `ValidateShowWhen` becomes `ValidateConditions(contentType, rules, compositions)`: one private helper checks one member (`rule` name, selector, collects the edges) and is called twice. Rule name `Mandatory when`. Messages are those of `ConditionCheck.Message` and `Mandatory when on 'b': exactly one condition is supported.` The cycle check stays for `showWhen` only. `GetManyAsync` for the compositions is still loaded only when a section has `ShowWhen`.
- A rule on a property that is mandatory in Umbraco is accepted (it is ignored and warned about in Task 2).
- Clean-up: `RemoveOrphanedConditions` treats both members; it returns which rule was removed from which property, and the log line names it: `removed "show only when"` / `removed "mandatory when"` … `: the property it depended on is gone.`

- [ ] **Step 1:** Add "Corrections from planning" to the spec and set its status line.
- [ ] **Step 2:** Tests. Serializer: `{"properties":{"<key>":{"mandatoryWhen":[{"trigger":"<guid>","comparison":"equals","value":"true"}]}}}` round-trips; `MandatoryWhen` is typed and `Extra` is null; a section with only `MandatoryWhen` has `IsEmpty == false`. Mapper: `ToRules` and `ToResponse` keep it; a `null` entry is dropped. Service: each `ConditionProblem` gives `SaveRulesStatus.Invalid` with the message starting `Mandatory when on '`; two conditions refused; `mandatoryWhen: []` stored as absent; `a` mandatory when `b` together with `b` mandatory when `a` is **saved**; a save with only `mandatoryWhen` does not call `GetManyAsync`; a rule on a mandatory property is saved; a section with both members is saved and both are checked. Handler: the trigger of a `mandatoryWhen` removed → that member removed, `showWhen` of the same section with another, existing trigger stays; the warning names "mandatory when".
- [ ] **Step 3:** Run `dotnet test src --filter "FullyQualifiedName~RuleSetSerializerTests|FullyQualifiedName~DocTypeRulesServiceTests|FullyQualifiedName~ContentTypeHandlerTests|FullyQualifiedName~RuleModelMapperTests"`. Expected: does not compile.
- [ ] **Step 4:** Write the member, the model, the mapper lines, and the three changes.
- [ ] **Step 5:** Run the filter. Expected: pass, the existing `showWhen` tests included. `dotnet build src`: 0 warnings.
- [ ] **Step 6:** Commit: `feat: store and validate mandatoryWhen on a property`.

### Task 2: Effective rules, warnings, and hiding per user group

**Files:**
- Create: `*.Core/Conditions/ConditionResolver.cs`, `ConditionWarnings.cs`
- Create: `*.Infrastructure/Mandatory/MandatoryWhenContributor.cs`, `MandatoryWhenWarningProvider.cs`
- Modify: `*.Infrastructure/Conditions/ShowWhenContributor.cs`, `ShowWhenWarningProvider.cs` (use the two extracted classes; behaviour unchanged)
- Modify: `*.Core/Rules/EffectivePropertyRules.cs`, `HideEligibility.cs`, `*.BackOffice/Models/EffectivePropertyRulesModel.cs`, `RuleModelMapper.cs`
- Modify: `*.Infrastructure/Groups/GroupRulesContributor.cs`, `GroupRulesWarningProvider.cs`, `*.Infrastructure/Extensions/UmbracoBuilderExtensions.cs` (new private `AddConditionalMandatory`, called last)
- Test: `*.Infrastructure.Tests/Conditions/ConditionResolverTests.cs`, `*.Infrastructure.Tests/Mandatory/MandatoryWhenContributorTests.cs`, `MandatoryWhenWarningProviderTests.cs`, `Rules/HideEligibilityTests.cs`, `Groups/GroupRulesContributorTests.cs`, `GroupRulesWarningProviderTests.cs`, `*.BackOffice.Tests/RuleModelMapperTests.cs`

**Interfaces — Produces:**

```csharp
// EffectivePropertyRules and its model, next to ShowWhen:
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public List<EffectiveCondition>? MandatoryWhen { get; set; }

internal static class ConditionResolver
{
    // null when any condition has a problem: all or nothing.
    public static List<EffectiveCondition>? Resolve(IContentType contentType, IPropertyType property,
        IReadOnlyList<RuleCondition> conditions, IReadOnlyDictionary<Guid, IPropertyType> properties);
}
internal static class ConditionWarnings
{
    // rule: "Show only when" | "Mandatory when"; code: "showWhen" | "mandatoryWhen". The first problem, or null.
    public static RuleWarning? Find(string rule, string code, IContentType contentType, IPropertyType property,
        IReadOnlyList<RuleCondition> conditions, IReadOnlyDictionary<Guid, IPropertyType> properties);
}
internal static class HideEligibility
{
    public static bool CanHide(IPropertyType propertyType);                                   // unchanged
    public static bool HasMandatoryWhen(PropertyRules? rules);                                // a stored rule, usable or not
    public static bool CanHideForGroups(IPropertyType propertyType, PropertyRules? rules);    // CanHide && !HasMandatoryWhen
    // replaces CanHide(PropertyGroup, IContentTypeBase): every property in it passes CanHideForGroups
    public static bool CanHide(PropertyGroup container, IContentTypeBase owner, IReadOnlyDictionary<Guid, PropertyRules> rules);
}
```

Decisions:

- `MandatoryWhenContributor`: for every stored section in `context.Properties` with `MandatoryWhen`, find the property in `context.ContentType.CompositionPropertyTypes`; skip when it is not found, when `property.Mandatory` (Umbraco's own applies), or when `ConditionResolver.Resolve` gives nothing. Otherwise set `MandatoryWhen` on the effective entry, creating it when needed. It does not look at `ShowWhen`, `Hidden` or `CanHide`.
- `ShowWhenContributor` keeps `HideEligibility.CanHide(property)`: a property with both rules gets both in the effective rules.
- `GroupRulesContributor`: a property is hidden only when also `!HideEligibility.HasMandatoryWhen(rules)`; the container check passes `context.Properties`.
- `DocTypeRulesService.Merge` is not changed.
- Warnings of `MandatoryWhenWarningProvider`, one per property, the first that applies:
  - `mandatoryWhen.mandatory`: `"Mandatory when" is ignored: the property is mandatory in Umbraco.`
  - then `ConditionWarnings.Find`, which gives the texts of `ShowWhenWarningProvider` with the other rule name: `mandatoryWhen.triggerMissing`, `mandatoryWhen.comparison`, `mandatoryWhen.variation`, `mandatoryWhen.invalid`.
- Warnings of `GroupRulesWarningProvider`, new code `hideIgnoredMandatoryWhen`: for a property with `HideForGroups` and a `mandatoryWhen` rule that is not already warned as mandatory: `This rule is ignored: the property has a "mandatory when" rule.`; for a container: `This rule is ignored: the tab or group holds a property with a "mandatory when" rule.` (only when no property in it is mandatory in Umbraco; that warning wins).

- [ ] **Step 1:** Tests. Resolver: the cases of `ShowWhenContributorTests` that concern resolving, moved; one failing condition of two gives `null`. Contributor: a valid rule gives `TriggerAlias`, `Kind`, `Comparison`, `Value`, both variation flags; skipped for a mandatory property, a missing trigger, a comparison that no longer fits, a trigger that started to vary; a composition's rule applies to the type that uses it; a property with `ShowWhen` and `MandatoryWhen` has both after `ShowWhenContributor` and `MandatoryWhenContributor` ran, in either order; the stored section is the same instance, unchanged. Warning provider: one test per code; none for a valid rule; mandatory wins. `HideEligibilityTests`: `CanHideForGroups` for the four combinations of mandatory and rule; a container with one `mandatoryWhen` property cannot be hidden, a group inside a tab counts. Group contributor: user in the group, property with `mandatoryWhen` → `Hidden == false`; its tab → not hidden; `ReadOnly` still set. Group warnings: both new texts; not doubled with `hideIgnoredMandatory`. Mapper: `MandatoryWhen` of the effective rules maps member for member.
- [ ] **Step 2:** Run `dotnet test src --filter "FullyQualifiedName~Conditions|FullyQualifiedName~Mandatory|FullyQualifiedName~Groups|FullyQualifiedName~HideEligibilityTests|FullyQualifiedName~RuleModelMapperTests"`. Expected: does not compile.
- [ ] **Step 3:** Extract the two classes, write the contributor and the provider, change the three group files, register `AddSingleton<IEffectiveRulesContributor, MandatoryWhenContributor>()` and `AddSingleton<IRuleWarningProvider, MandatoryWhenWarningProvider>()`.
- [ ] **Step 4:** Run the filter, then `dotnet test src`. Expected: pass, with the tests of `ShowWhenContributor` and `ShowWhenWarningProvider` untouched and green. `dotnet build src`: 0 warnings.
- [ ] **Step 5:** Commit: `feat: effective mandatoryWhen, its warnings, and no hiding per user group for such a property`.

### Task 3: The decision, in C# and in TypeScript

**Files:**
- Create: `src/test/mandatory-cases.json`
- Create: `*.Core/Conditions/ConditionalMandatory.cs`; `src/conditions/mandatory.ts`
- Modify: `src/test/*.Infrastructure.Tests/*.csproj` (copy the JSON to the output, as for `condition-cases.json`)
- Test: `*.Infrastructure.Tests/Conditions/ConditionalMandatoryTests.cs`; `src/conditions/mandatory.test.ts`

**Interfaces — Produces:**

```csharp
internal static class ConditionalMandatory
{
    // culture: the language the property is judged in, null for an invariant property.
    // read(alias, culture): the raw value of a sibling; culture null is the invariant value.
    public static bool IsMandatory(EffectivePropertyRules rules, string? culture, Func<string, string?, object?> read);
}
```

```ts
// conditions/mandatory.ts
export type MandatoryRules = { mandatoryWhen?: EffectiveConditionModel[] | null; showWhen?: EffectiveConditionModel[] | null };
export function isMandatory(rules: MandatoryRules, culture: string | null, read: (alias: string, culture: string | null) => unknown): boolean;
/** What the browser calls empty for a property it has no editor for: the evaluator's "is empty" of kind `other`. */
export function isEmptyValue(value: unknown): boolean;
```

Decisions:

- Mandatory when: `mandatoryWhen` has at least one condition, every one of them holds, and every condition of `showWhen` holds. A trigger is read with `culture` when its condition has `triggerVariesByCulture`, otherwise with `null`. Each condition is judged by the existing evaluator.
- `mandatory-cases.json` is an array of `{ "name", "mandatoryWhen", "showWhen"?, "values": [{ "alias", "culture"?, "browser", "stored" }], "culture", "expected" }`; conditions in the effective shape. Both sides run every case twice, once with the `browser` raws and once with the `stored` raws. At least:

| Prefix | Cases |
|---|---|
| `plain-` | toggle on / off / never saved (no value entry); text `" ABC "` equals `abc`; a dropdown that contains the option |
| `shown-` | mandatory condition holds and show condition holds → true; show condition does not hold → false; mandatory does not hold, show holds → false |
| `culture-` | trigger varies, on in `da` only: `da` → true, `en-US` → false; invariant trigger with `culture: "da"` reads the entry without a culture; a language without any entry → judged on the missing value |
| `none-` | no `mandatoryWhen`, an empty list → false, also when `showWhen` holds |

- [ ] **Step 1:** Write the JSON and both test files (the NUnit one reads the file from the test directory like `ConditionEvaluatorTests`; the Vitest one like `condition-evaluator.test.ts`). Add Vitest cases for `isEmptyValue`: `null`, `undefined`, `''`, `'  '`, `[]`, `{}`, a block value without blocks → true; `0`, `false`, `'x'`, `[1]` → false.
- [ ] **Step 2:** Run `dotnet test src --filter "FullyQualifiedName~ConditionalMandatoryTests"` and `npm test -- conditions`. Expected: fail, missing.
- [ ] **Step 3:** Write both.
- [ ] **Step 4:** Run both again. Expected: pass, the same number of table cases on each side. `dotnet build src`: 0 warnings.
- [ ] **Step 5:** Commit: `feat: one decision for "mandatory now", proven equal on server and client`.

### Task 4: The decorator for a page's own properties

**Files:**
- Create: `*.Infrastructure/Mandatory/ConditionalMandatoryRules.cs`, `MandatoryValueCheck.cs`, `ConditionalMandatoryValidationService.cs`, `PropertyValidationDecoration.cs`
- Modify: `*.Infrastructure/Extensions/UmbracoBuilderExtensions.cs` (`AddConditionalMandatory`)
- Test: `*.Infrastructure.Tests/Mandatory/ConditionalMandatoryValidationServiceTests.cs`, `ConditionalMandatoryRulesTests.cs`, `PropertyValidationDecorationTests.cs`

**Interfaces — Consumes:** `ConditionalMandatory.IsMandatory` (Task 3); `EffectivePropertyRules.MandatoryWhen`/`ShowWhen` (Task 2); `IDocTypeRulesService.GetEffectiveAsync`; `RulesStartupState.IsStarting`.

**Interfaces — Produces:**

```csharp
internal sealed class ConditionalMandatoryRules(Lazy<IDocTypeRulesService> service, IRuntimeState runtimeState,
    RulesStartupState startup, ILogger<ConditionalMandatoryRules> logger)
{
    // Property key → its effective rules, only for properties with MandatoryWhen. Empty while starting, and when reading fails (logged as error).
    public IReadOnlyDictionary<Guid, EffectivePropertyRules> Get(Guid contentTypeKey);
}
internal sealed class MandatoryValueCheck(IPropertyValidationService inner, PropertyEditorCollection editors, IDataTypeService dataTypes)
{
    // The results Umbraco gives for this value when the property is required; empty when it has a value, or when editor or data type are missing.
    public IReadOnlyList<ValidationResult> Missing(IPropertyType propertyType, object? value, PropertyValidationContext context);
}
internal sealed class ConditionalMandatoryValidationService : IPropertyValidationService   // (inner, IServiceProvider)
internal static class PropertyValidationDecoration
{
    public static void Decorate(IServiceCollection services);   // throws InvalidOperationException when nothing is registered
}
```

Decisions:

- Registration (`Decorate`): take the **last** descriptor of `IPropertyValidationService`, remove it, and add a singleton factory that builds the original from that descriptor (its type with `ActivatorUtilities.CreateInstance`, its factory, or its instance) and wraps it. `ConditionalMandatoryRules` and `MandatoryValueCheck` are created by the decorator on first use from the `IServiceProvider`, never in its constructor: the rules service depends on Umbraco services that depend on property editors.
- `ConditionalMandatoryRules.Get`: `GetEffectiveAsync([key], [], CancellationToken.None).GetAwaiter().GetResult()`. The interface is synchronous and Umbraco calls it inside the publish scope; the protection and creation handlers already read the rules there. Error text: `Doctype Rules: the rules of document type {DocumentTypeKey} cannot be read, so no property is mandatory through "mandatory when".`
- `MandatoryValueCheck.Missing`: editor from `PropertyEditorCollection[alias]`, data type from `IDataTypeService.GetAsync(propertyType.DataTypeKey)` (the `GetDataType(int)` Umbraco itself uses is obsolete); then `inner.ValidatePropertyValue(editor, dataType, value, true, null, propertyType.MandatoryMessage, null, context)`.
- `IsPropertyValid` and both `ValidatePropertyValue` overloads forward (the three-parameter one gets its block check in Task 5). Umbraco calls `IsPropertyValid` on itself, never through the interface (`PropertyValidationService.cs:190-221`).
- `IsPropertyDataValid(content, out invalid, impact)`: call the original first and keep its answer and its array. Then, when `impact` is not null and `Get(content.ContentType.Key)` is not empty, for every `IProperty` of `content.Properties` that has rules and is not already in the original's array:
  - the cultures to judge, mirroring `PropertyValidationService.cs:178-222`: `ImpactsOnlyInvariantCulture` → the invariant value, only for a property that does not vary; `ImpactsAllCultures` → the invariant value, or every culture of `content.AvailableCultures` for a property that varies; explicit culture → that culture for a property that varies, and for one that does not the invariant value only when `impact.ImpactsAlsoInvariantProperties || !content.Published`;
  - for each: `ConditionalMandatory.IsMandatory(rules, culture, (alias, c) => content.GetValue(alias, c, null, false))`, and when it holds `MandatoryValueCheck.Missing(property.PropertyType, property.GetValue(culture, null, false), …)`; any result adds the property to the array (once) and makes the answer `false`.
  - "varies" is `ConditionCheck`'s notion and is in the resolved condition (`VariesByCulture`); use that flag.
- Any exception in the package's own part is caught, logged as error (`Doctype Rules: checking "mandatory when" failed for document {DocumentKey}; Umbraco's own validation decides.`) and the original's answer is returned. An exception of the original is not caught.

- [ ] **Step 1:** Tests with a mocked original, a fake rules source and mocked `IContent`/`IProperty` (see `ConditionTestTypes.cs` for types):
  - all four members forward their arguments and return the original's result when there are no rules; `Get` is not called when `impact` is null;
  - toggle on, text empty → `false`, the text property in `invalidProperties`; toggle off → the original's answer; text filled → the original's answer;
  - the original already has an invalid property → both are in the array; a property the original already reported is not asked again;
  - a rule with `ShowWhen` whose condition does not hold → not invalid;
  - explicit culture `da`, property varies, trigger varies: only `da` is read; invariant trigger: read with `null`;
  - explicit culture, invariant property: judged when `ImpactsAlsoInvariantProperties`, when `!Published`, not otherwise;
  - `ImpactsAllCultures` with `AvailableCultures` `en-US`, `da`, condition holds in `da` only and `da` is empty → invalid;
  - **Review Focus 4:** a language with no values at all, invariant trigger on → invalid for that language;
  - **Review Focus 1:** no editor for the alias, and `GetAsync` returning `null` → `Missing` is empty, nothing throws, the original's answer stands;
  - the rules source throws → original's answer, one error logged; the original throws → it propagates.
  - `ConditionalMandatoryRulesTests`: starting → empty and the service is not called; the service throws → empty and logged; only properties with `MandatoryWhen` are returned.
  - **Review Focus 3:** `PropertyValidationDecorationTests`: descriptor by type, by factory, by instance → the resolved service is the decorator and its `ValidatePropertyValue` reaches the original; two registrations → the last one is wrapped and only one remains; none → `InvalidOperationException`; resolving the decorator does not resolve `IDocTypeRulesService`.
- [ ] **Step 2:** Run `dotnet test src --filter "FullyQualifiedName~Mandatory"`. Expected: does not compile.
- [ ] **Step 3:** Write the four classes; call `PropertyValidationDecoration.Decorate(builder.Services)` in `AddConditionalMandatory`.
- [ ] **Step 4:** Run the filter and `dotnet test src`. Expected: pass. `dotnet build src`: 0 warnings (an obsolete Umbraco member is a warning: use the one named above).
- [ ] **Step 5:** Commit: `feat: refuse a publish while a conditionally mandatory property is empty`.

### Task 5: Blocks

**Files:**
- Create: `*.Infrastructure/Mandatory/BlockMandatoryWalker.cs`
- Modify: `*.Infrastructure/Mandatory/ConditionalMandatoryValidationService.cs`
- Test: `*.Infrastructure.Tests/Mandatory/BlockMandatoryWalkerTests.cs`, `ConditionalMandatoryValidationServiceTests.cs`

**Interfaces — Consumes:** `ConditionalMandatoryRules.Get`, `MandatoryValueCheck.Missing`, `ConditionalMandatory.IsMandatory` (Tasks 3, 4). Umbraco, all public: `BlockEditorValues<TValue, TLayout>.DeserializeAndClean` / `ConvertAndClean`, `BlockListEditorDataConverter`, `BlockGridEditorDataConverter`, `SingleBlockEditorDataConverter`, `RichTextEditorBlockDataConverter`, `RichTextPropertyEditorHelper.TryParseRichTextEditorValue`, `IBlockEditorElementTypeCache`, `JsonPathExpression.MissingPropertyValue`, `NestedValidationResults`, `NestedJsonPathValidationResults`.

**Interfaces — Produces:**

```csharp
internal sealed record BlockFinding(string JsonPath, IReadOnlyList<ValidationResult> Results);
internal sealed class BlockMandatoryWalker(/* rules, value check, element type cache, json serializer, logger */)
{
    public static bool IsBlockEditor(string propertyEditorAlias);   // BlockList, BlockGrid, SingleBlock, RichText of Constants.PropertyEditors.Aliases
    // One level, with Umbraco's paths. skip: the paths the original already reported.
    public IReadOnlyList<BlockFinding> Find(string propertyEditorAlias, object? value, PropertyValidationContext context, ISet<string> skip);
    // All levels, no paths: is there an empty conditionally mandatory field anywhere in the value.
    public bool HasMissing(string propertyEditorAlias, object? value, PropertyValidationContext context);
}
```

Decisions:

- The value is read with Umbraco's own `BlockEditorValues` for the editor's value and layout types, so the cleaned blocks and their order are exactly what Umbraco's validator sees. Rich text: parse first, then `ConvertAndClean(value.Blocks)`; its groups are `blocks.contentData` and `blocks.settingsData`.
- Passes, mirroring `BlockEditorValidatorBase.cs:24-55`: the context's culture (`null` for `null` and for `*`); then, when that is `null`, each culture of `CulturesBeingValidated` (for `*`: each distinct culture of `Expose`), otherwise once more with `null`. Segments are not walked: a property with the rule never varies by segment.
- In a pass with culture `c` (`BlockEditorValidatorBase.cs:74-134`): content items are those exposed for `c` (all exposed when `c` is null), settings items those whose layout entry belongs to such a content item; `i` is the index in that filtered list, per group. For each item, `rules = Get(item.ContentTypeKey)`; for each rule property whose "varies" equals `c is not null`: `IsMandatory(rules, c, read)` where `read` finds the item's value by alias and culture (a missing one is `null`); when it holds, `Missing(propertyType, value, context)`.
- Path of a finding: `{group}[{i}].values[{j}].value` with `j` the index of the value entry in `item.Values`; without an entry `{group}[{i}].values[{JsonPathExpression.MissingPropertyValue(alias, c, null)}].value`.
- With paths, an invariant property inside a block is judged only when Umbraco would validate it (`PropertyValidationService.cs:83-90`): `AllowEditInvariantFromNonDefault`, or the default language is in `CulturesBeingValidated`. Without paths (`HasMissing`) that rule is not applied: the page-level rule of Task 4 already decided that this value is checked.
- `HasMissing` also descends: for every value of every walked item whose property editor is a block editor, it calls itself with that value and the same context.
- The decorator:
  - `ValidatePropertyValue(IPropertyType, value, context)`: the original's results first. When `IsBlockEditor(propertyType.PropertyEditorAlias)`: collect the JSON paths in the original's results (walk `INestedValidationResults` / `IJsonPathValidationResult` as `JsonPathValidator` does; it is internal), call `Find`, and append one `NestedValidationResults` holding one `NestedJsonPathValidationResults(path)` per finding with the finding's results in it. Umbraco's controller adds paths to a `SortedDictionary` (`ContentControllerBase.cs:145,152`): the same path twice is a 500, hence `skip`.
  - `IsPropertyDataValid`: for every property of the page with a block editor that is not yet invalid, for each culture Task 4's rule gives, `HasMissing` with the context Umbraco would use there (`Empty()`, `CultureAndSegment("*", null)`, `CultureAndSegment(culture, null)`, or `Culture = null` with `CulturesBeingValidated = [culture]` for an invariant block property under an explicit culture) → invalid.
- A walker that throws is caught by the decorator as in Task 4. The walker itself returns nothing for a value it cannot read.
- Blocks in media items and members are checked too: the service is shared and element types have rules. Accepted by the spec.

- [ ] **Step 1:** Tests, with block values built as the E2E helper `blockListValue` builds them (content, settings, layout, expose):
  - toggle on and text empty in the second of two blocks → one finding at `contentData[1].values[<j>].value`; text missing from the values → the `MissingPropertyValue` path; toggle off → none;
  - a block that is not exposed is not walked and does not count for `i`; a block that is not in the layout neither;
  - settings: finding at `settingsData[0]…`, judged on the settings' own values;
  - rich text: path starts with `blocks.contentData[0]`;
  - a path in `skip` gives no finding;
  - element type varies, page in `en-US` and `da`, block exposed in both, toggle on in `da` only → one finding, read from the `da` values; invariant property in the block with `CulturesBeingValidated = ["da"]`, default `en-US`, editing invariant from non-default off → no finding with paths, `HasMissing` true;
  - `HasMissing` finds a field two levels down (block list in a block grid area block); `Find` does not;
  - **Review Focus 2:** `null`, `""`, `"not json"`, `{}`, a rich text value with `blocks: null`, an element type the cache does not return → no finding, no exception;
  - decorator: the original's results come first and are unchanged; the appended result is an `INestedValidationResults` whose child has the path; nothing is appended for a textbox; a page whose only problem is in a block → `IsPropertyDataValid` false with the block property in the array.
- [ ] **Step 2:** Run `dotnet test src --filter "FullyQualifiedName~Mandatory"`. Expected: fail.
- [ ] **Step 3:** Write the walker and the two decorator changes.
- [ ] **Step 4:** Run the filter and `dotnet test src`. Expected: pass. `dotnet build src`: 0 warnings.
- [ ] **Step 5:** Commit: `feat: conditionally mandatory properties inside blocks, with Umbraco's paths`.

### Task 6: Integration tests and the generated client

**Files:**
- Create: `src/test/*.Integration.Tests/Mandatory/MandatoryWhenPublishTests.cs` (derive from `DocTypeRulesTestBase`), `MandatoryWhenBlockTests.cs`, `MandatoryWhenBootTests.cs`
- Create: `src/test/*.Integration.Tests/ManagementApi/MandatoryWhenApiTests.cs` (derive from `RulesApiTestBase`)
- Modify: `src/test/*.Integration.Tests/Rules/ContentTypeNotificationTests.cs`
- Regenerate: `src/code/*.BackOffice.Client/src/api/*`

- [ ] **Step 1:** Write the tests. Types: a toggle `showButton` and a textbox `buttonText` with `mandatoryWhen: showButton equals true`.
  - `MandatoryWhenPublishTests`: the resolved `IPropertyValidationService` is `ConditionalMandatoryValidationService`. Toggle on, text empty: `IContentPublishingService.PublishAsync` → `ContentInvalid` with `buttonText` in `InvalidPropertyAliases`; `IContentService.Publish` → `FailedPublishContentInvalid` with it in `InvalidProperties`; `PublishBranch` → the page is not published; a release date in the past and `PerformScheduledPublish` → not published. In each, `IContentService.Save` succeeded first and the page stays unpublished. Toggle off, and toggle on with text → published, all four. A variant type with two languages, toggle varying, on in `da` only: publishing `en-US` succeeds, publishing `da` fails. With "show only when" on the same property whose condition does not hold → published. A type without rules with an Umbraco-mandatory property behaves as before (empty → refused, filled → published). Rules made unreadable (replace `IDocTypeRulesStore` with one that throws, as `CreationFilterFailureTests` does) → published.
  - `MandatoryWhenBlockTests`: block list with one block (toggle on, text empty) → `PublishAsync` and `IContentService.Publish` refused; a block grid with a block list inside an area block → both refused; `IContentEditingService.ValidateUpdateAsync` → one `PropertyValidationError` for the block property with `JsonPath` `.contentData[0].values[…].value`, and no two errors with the same alias, culture and path when the text property also has a validation pattern that fails; the block not exposed → published.
  - `MandatoryWhenApiTests`: `PUT` then `GET /document-type/{key}` returns `mandatoryWhen` as sent, without `triggerAlias`; `GET /effective` has `mandatoryWhen[0]` with `triggerAlias`, `kind`, `comparison`, `value` and no `trigger`; after the property was made mandatory: no `mandatoryWhen` in effective, warning `mandatoryWhen.mandatory` on `GET`; a property with `hideForGroups` for the user's group and `mandatoryWhen`: `hidden` absent, `canHide` absent, warning `hideIgnoredMandatoryWhen`; `PUT /umbraco/management/api/v1/document/{id}/publish` with toggle on and text empty → 400, title `Invalid document`, `invalidProperties` contains `buttonText`, and the page is not published; OpenAPI: `mandatoryWhen` is not in `required` of `PropertyRulesModel` and `EffectivePropertyRulesModel`.
  - `MandatoryWhenBootTests`: a boot on an empty database with content published by a package migration succeeds (pattern: `ProtectedTypesProviderBootTests`).
  - `ContentTypeNotificationTests`: deleting the trigger and saving the type removes `mandatoryWhen`.
- [ ] **Step 2:** Run `dotnet test src --filter "FullyQualifiedName~MandatoryWhen|FullyQualifiedName~ContentTypeNotificationTests"`. Expected: pass, or a failure that shows a real gap in Tasks 1–5; fix it there, with a unit test first. Then run everything: `dotnet test src`. Expected: pass, the existing protection, creation and show-when suites included.
- [ ] **Step 3:** Build the client (`npm ci && npm run build`), start the test site in the background, wait for `https://localhost:44401/umbraco/swagger/doctype-rules/swagger.json`, then in the client folder `$env:NODE_TLS_REJECT_UNAUTHORIZED='0'; npm run generate-client`. Expected: `mandatoryWhen?` on `PropertyRulesModel` and `EffectivePropertyRulesModel` in `src/api/types.gen.ts`, nothing else changed, no dev-machine URL in the diff. Stop the site. `npm test`: pass.
- [ ] **Step 4:** Commit: `test: conditional mandatory on every publish path; regenerate the client`.

### Task 7: The "Mandatory when" box, and the controls that give way to it

**Files:**
- Move: `src/show-when/show-when-control.ts` → `src/conditions/condition-control.ts` (and its test)
- Create: `src/conditions/condition-editor.element.ts`, `src/mandatory-when/mandatory-when-editor.element.ts`, `src/mandatory-when/manifests.ts`
- Modify: `src/show-when/show-when-editor.element.ts` (a subclass), `src/rules/property-key-references.ts`, `src/rules/can-hide.ts`, `src/rules/rules-workspace.context.ts` (`changed`), `src/groups/property-groups-editor.element.ts`, `src/groups/containers-list.ts`, `src/groups/containers-editor.element.ts`, `src/manifests.ts`, `src/localization/en.ts`, `.github/scripts/check-package.ps1` and `.github/scripts/tests/check-package.tests.ps1`
- Test: `src/conditions/condition-control.test.ts`, `src/rules/can-hide.test.ts`, `src/rules/rules-draft.test.ts`, `src/rules/rules-workspace.context.test.ts`, `src/groups/containers-list.test.ts`, `src/mandatory-when/manifests.test.ts`

**Interfaces — Produces:**

```ts
// conditions/condition-control.ts — everything show-when-control.ts exported, plus:
export type ConditionMember = 'showWhen' | 'mandatoryWhen';
export function readCondition(section: Record<string, unknown>, member: ConditionMember): StoredCondition | undefined;
export function writeCondition(member: ConditionMember, condition: StoredCondition | undefined): Record<string, StoredCondition[] | undefined>;
// readShowWhen and writeShowWhen stay, as calls of these two.

// conditions/condition-editor.element.ts
export abstract class DocTypeRulesConditionEditorElement extends UmbLitElement implements DocTypeRulesPropertyEditorElement {
  protected abstract readonly member: ConditionMember;
  protected abstract readonly mark: string;            // 'dtr-show-when' | 'dtr-mandatory-when'; parts get `${mark}-trigger` etc.
  protected abstract readonly headline: string;        // localization keys
  protected abstract readonly description: string;
  protected abstract readonly notAvailable: string;    // the reason shown when the property is mandatory
}

// rules/can-hide.ts
export function canHide(propertyType): boolean;                                                   // unchanged
export function hasMandatoryWhen(section: Record<string, unknown> | undefined): boolean;          // a non-empty array
export function canHideForGroups(propertyType, section: Record<string, unknown> | undefined): boolean;
export type ContainerHideBlock = 'mandatory' | 'mandatoryWhen' | undefined;
export function containerHideBlock(containerId: string, contentType, sectionOf: (propertyUnique: string) => Record<string, unknown> | undefined): ContainerHideBlock;
// canHideContainer(containerId, contentType, sectionOf) = containerHideBlock(...) === undefined

// rules/rules-workspace.context.ts
readonly changed: Observable<number>;   // a count that goes up on every setDocument, setProperty, setContainer, discard of a hold, and reload of the draft
```

Decisions:

- The base class is the present element with the five members above in place of its literals; the row labels and the comparison texts (`showWhenProperty`, `showWhenIs`, `showWhenEquals`, …) are shared as they are. `doc-type-rules-show-when-editor` keeps its tag, alias, marks and texts: its browser tests must pass unchanged.
- `doc-type-rules-mandatory-when-editor`: alias `DocTypeRules.PropertyEditor.MandatoryWhen`, type `docTypeRulesPropertyEditor`, weight 150 (below "Show only when"), lazy `element: () => import(...)`. Trigger candidates are those of "show only when".
- Texts: `mandatoryWhenHeadline: 'Mandatory when'`, `mandatoryWhenDescription: 'The property is mandatory while another property of this type has the value below: the page cannot be published while it is empty. A draft can always be saved. Nobody is exempt.'`, `mandatoryWhenNotAvailable: 'Not available: the property is already mandatory.'`, `notAvailableMandatoryWhen: "Not available for a property with a 'mandatory when' rule."`, `notAvailableMandatoryWhenContainer: "Not available: it holds a property with a 'mandatory when' rule."`.
- Key references: one factory `conditionKeyReference(member)` gives `read`, `rewrite` and `remove`; the list holds it for both members. The present `showWhen` entry becomes a call of it.
- `property-groups-editor`: the hide picker is disabled when the property is mandatory (text as today) or when `hasMandatoryWhen` of its draft section (text `notAvailableMandatoryWhen`); it observes `changed` to render again. Stored groups stay in the draft; nothing is removed.
- `containers-list` takes `sectionOf` and gives each row `hideBlock: ContainerHideBlock` next to `canHide`; `containers-editor` shows the matching text and observes `changed`.
- Package check: add `mandatory-when-editor.element-????????.js`, and the chunk the shared base lands in when Vite splits it out (read the build output; add what it lists).

- [ ] **Step 1:** Tests. `condition-control.test.ts`: the moved tests, plus `readCondition`/`writeCondition` for `mandatoryWhen` and that reading one member ignores the other. `can-hide.test.ts`: `canHideForGroups` for the four combinations; `containerHideBlock` gives `mandatory` before `mandatoryWhen`, counts a group inside a tab, ignores other containers. `rules-draft.test.ts`: with the real `propertyKeyReferences`, a `mandatoryWhen` on an unsaved property that points at an unsaved trigger points at the trigger's final key after `rekey`; a deleted trigger removes `mandatoryWhen` and leaves a `showWhen` with another trigger. `rules-workspace.context.test.ts`: `changed` emits after `setProperty` and not before. `containers-list.test.ts`: `hideBlock` per row. `manifests.test.ts`: alias, type, weight.
- [ ] **Step 2:** Run `npm test -- conditions can-hide rules-draft rules-workspace containers-list mandatory-when`. Expected: fail.
- [ ] **Step 3:** Move the module (update imports), extract the base class, write the subclass, the key reference factory, the `can-hide` functions, `changed`, the two group controls, the texts and the manifest.
- [ ] **Step 4:** Run `npm test` and `npm run build`. Expected: pass; the build lists `mandatory-when-editor.element-*.js`. Run `pwsh .github/scripts/tests/check-package.tests.ps1`. Expected: pass.
- [ ] **Step 5:** Commit: `feat: the "Mandatory when" box, sharing the condition editor`.

### Task 8: The feature in the content editor

**Files:**
- Create: `src/mandatory-when/mandatory-when-feature.ts`, `mandatory-when.context.ts`, `mandatory-when.context-token.ts`, `mandatory-when-property.context.ts`, `property-editor-uis.ts`
- Modify: `src/mandatory-when/manifests.ts`, `src/entry.ts` (start `property-editor-uis`)
- Test: `mandatory-when-feature.test.ts`, `mandatory-when.context.test.ts`, `mandatory-when-property.context.test.ts`, `property-editor-uis.test.ts`, `manifests.test.ts`

**Interfaces — Consumes:** `isMandatory`, `isEmptyValue` (Task 3); `EffectiveRules` with `properties[key].mandatoryWhen` (Task 6); `EffectiveRulesTarget` (`part`, `structure`, `validation`, `getValue`, `observeValue`); `onApply` of both rules contexts. Umbraco 17.0.2: `UMB_PROPERTY_CONTEXT` (`getAlias`, `variantId`, `validation`, `setValidation`), `UMB_PROPERTY_DATASET_CONTEXT.getUnique()`, `UmbDataPathPropertyValueQuery`, `UMB_VALIDATION_EMPTY_LOCALIZATION_KEY`, `UmbValidator`, the `propertyContext` manifest type with `forPropertyEditorUis`.

**Interfaces — Produces:**

```ts
// mandatory-when-feature.ts
export const MANDATORY_MESSAGE_TYPE = 'DocTypeRules.MandatoryWhen';
export type MandatoryWhenTarget = Pick<EffectiveRulesTarget, 'part' | 'structure' | 'getValue' | 'observeValue'> & { readonly validation: EffectiveRulesTarget['validation'] };
export class MandatoryWhenFeature {
  constructor(cultures: Observable<readonly string[]>);          // as ShowWhenFeature
  apply(rules: EffectiveRules | undefined, target: MandatoryWhenTarget): void;
  /** Emits at once and on every change. culture: the property's own, null when it does not vary. */
  mandatory(part: RulesTargetPart, alias: string, culture: string | null): Observable<boolean>;
  destroy(): void;
}
// mandatory-when.context.ts — one token, UMB_DOCTYPE_MANDATORY_WHEN_CONTEXT, alias 'DocTypeRules.MandatoryWhenContext', for both
export class DocTypeRulesMandatoryWhenDocumentContext extends UmbContextBase { mandatory(datasetUnique, alias, culture): Observable<boolean> }
export class DocTypeRulesMandatoryWhenBlockContext extends UmbContextBase { mandatory(datasetUnique, alias, culture): Observable<boolean> }
// mandatory-when-property.context.ts
export class DocTypeRulesMandatoryWhenPropertyContext extends UmbControllerBase {}   // the api of the propertyContext manifest
```

Decisions:

- `apply` per target, like `ShowWhenFeature`: ends what it followed, then follows the languages and every trigger of `mandatoryWhen` **and** `showWhen` of the properties that have `mandatoryWhen`, and recomputes on each emission: per property and per culture (each language of a page for a property whose condition has `variesByCulture`, otherwise one; for a block the block's language) `isMandatory(rules, culture, target.getValue)`. The alias of a property comes from `target.structure`; a property the structure does not have yet is not mandatory, and the structure's content types are followed too.
- The marker and the editor's own "required" behaviour: `DocTypeRulesMandatoryWhenPropertyContext` consumes `UMB_PROPERTY_CONTEXT`, `UMB_PROPERTY_DATASET_CONTEXT` and the nearest `UMB_DOCTYPE_MANDATORY_WHEN_CONTEXT`, observes `mandatory(datasetUnique, alias, culture)` and the property's `validation`, and calls `setValidation({ ...validation, mandatory: true })` while it holds. It remembers that it switched it on, puts `mandatory` back to `false` when the condition stops holding or it is destroyed, and never touches a property whose own validation is mandatory. A new `validation` from Umbraco (the property type changed) is taken as the new original. The document type's structure is never changed.
- The part of a property: the page context answers for the document's unique; the block context compares the dataset's unique with `content.getUnique()` and `settings.getUnique()` of `UMB_BLOCK_WORKSPACE_CONTEXT`. Check these members in the 17.0.2 types before use; if one is missing, stop and report.
- `propertyContext` manifest `DocTypeRules.PropertyContext.MandatoryWhen`, `api:` the class itself. `property-editor-uis.ts` observes `umbExtensionsRegistry.byType('propertyEditorUi')` and registers the manifest again (unregister, then register) with every alias when the set of aliases changed; the first registration happens in the entry point, with the aliases known then.
- Not rendered (another tab), pages only: for `part === 'document'` the feature adds itself as a validator to `target.validation` (when it is there; again on the next `apply` when not). `validate()` computes, for every property and culture that is mandatory now and whose value `isEmptyValue`, the path `$.values[${UmbDataPathPropertyValueQuery({ alias, culture, segment: null })}].value`, adds one message of type `MANDATORY_MESSAGE_TYPE` with body `UMB_VALIDATION_EMPTY_LOCALIZATION_KEY` for each path that has none of this type, and rejects when there is at least one; otherwise it resolves. It adds nothing before Umbraco validates.
- Messages of this type are removed by the feature: on every recompute, each of its messages whose property is no longer mandatory or no longer empty; all of them when `apply` gets other rules or the target goes. Nothing else removes them (Umbraco clears only `server` messages, the applier only `client` ones).
- No validator for block parts: there the server's path marks the field.
- Two `workspaceContext` manifests, `DocTypeRules.WorkspaceContext.MandatoryWhen.Document` (`Umb.Workspace.Document`) and `…MandatoryWhen.Block` (`Umb.Workspace.Block`), `api:` the class itself with the comment the groundwork uses. Languages as the show-when contexts read them. In `destroy`, `super.destroy()` before destroying a state.
- Umbraco 17.4 validates per variant (`validateByVariantIds`), 17.0.2 the whole context. Read both before writing the validator; the two-language browser test of Task 9 is the proof.

- [ ] **Step 1:** Tests for the feature with a fake target (values state, a structure with aliases, a fake validation with a real `UmbValidationMessagesManager` if it loads in Vitest, else a recording fake):
  - toggle off → `mandatory('document', 'buttonText', null)` emits `false`; on → `true`; off → `false`; the same value again emits nothing new;
  - with `showWhen` not holding → `false`, and it follows the show trigger too;
  - cultures `['en-US', 'da']`, toggle on in `da` only → `true` for `da`, `false` for `en-US`; a language added later is followed;
  - `validate()` with toggle on and text empty → rejects, one message at the path above with the type and the body; a second `validate()` adds no second message; text filled → the message is gone and `validate()` resolves; toggle off → gone; no message exists before the first `validate()`;
  - a block part: `mandatory('content', …)` follows the block's values and no validator is added;
  - **Review Focus 5:** `apply` with the rules of another document removes every message and emits `false` for the old property; `apply(undefined, target)` the same; rules that arrive after `mandatory()` was subscribed make it emit `true`; after `destroy` nothing is called.
  - Property context, with mocked Umbraco modules: switches `mandatory` on and back; leaves a property alone that is mandatory itself; a new `validation` while on keeps it on; destroyed while on → off; content and settings of a block are kept apart by the dataset's unique.
  - `property-editor-uis.test.ts`: registers with all aliases; registers again when one is added; not when the same set is emitted again.
  - Context tests (pattern: `show-when.context.test.ts`): registers `onApply`, unregisters, passes languages.
- [ ] **Step 2:** Run `npm test -- mandatory-when`. Expected: fail.
- [ ] **Step 3:** Write the feature, the contexts, the property context, the registration and the manifests.
- [ ] **Step 4:** Run `npm test` and `npm run build`. Expected: pass; no new chunk beyond Task 7's (the contexts are part of `entry-point.js`).
- [ ] **Step 5:** Commit: `feat: mark a conditionally mandatory property in the content editor`.

### Task 9: Browser tests

**Files:**
- Create: `src/test/*.E2E/tests/mandatory-when.spec.ts`
- Modify: `src/test/*.E2E/tests/helpers.ts` (`MandatoryWhen` type and `Backend.putMandatoryWhen` like `putShowWhen`; locators for the box by `dtr-mandatory-when…`; `publishThroughApi(document)` that returns the response instead of throwing; a locator for a property's mandatory marker and for its validation message)

Rebuild the client and restart the site first. Import `test` from `helpers.ts`. Check absence only after `waitForEffectiveRules` or something visible that proves the rules arrived. Every type has a toggle `showButton`, a textbox `buttonText` with the rule, and one more property that is always there; for the tab tests `buttonText` is on a second tab.

- [ ] **Step 1:** Write the tests:
  1. Page: toggle on, text empty, "Save and publish" → the draft is saved (reload: the toggle is on), the page is not published (`getDocument`), the text field shows the marker and the required message.
  2. Page: toggle off → published. Toggle on with text → published.
  3. Page: toggle on, text empty, "Save" → saved, no refusal notification.
  4. The marker appears when the toggle is switched on and goes when it is switched off, without a save, five times.
  5. Unopened tab: toggle on, the second tab never opened, "Save and publish" → not published, the second tab has its badge, and after opening it the field has the message; nothing is on the tab before the attempt.
  6. Two languages, toggle varies, on in the second only, text empty in both: publishing the first succeeds, publishing the second is refused and marks the field on that side.
  7. With "show only when" on the same property, its condition not holding, toggle of the mandatory rule on → published.
  8. Block list, inline, and 9. block in its dialog: toggle on and text empty in the block → the marker shows in the block; "Save and publish" of the page → not published, the block and the field are marked; toggle off → published.
  10. A block that was never opened (made through the API, toggle on, text empty): "Save and publish" → not published and the block is marked.
  11. The server alone: with the same page, `PUT …/document/{id}/publish` through the API → 400 `Invalid document`, `invalidProperties` has the alias, the page is not published; the same for the page with the block.
  12. Property settings: make the rule through the box, save, reopen → still set; stored `mandatoryWhen: [{ trigger, comparison: 'equals', value: 'true' }]`.
  13. A property that is mandatory shows "Not available: the property is already mandatory." in place of the box; switching mandatory off in the open settings brings the box back.
  14. With a "mandatory when" rule in the open settings, "Hide for user groups" is disabled with its text, and after the save the tab's row on the Rules tab is too.
  15. An element type's property has the box.
- [ ] **Step 2:** Run `npm run test:e2e -- mandatory-when.spec.ts`. Fix product code only through a failing unit test first. For the known hang: restart the site, remove `DTR E2E` leftovers through the API, run once more, and report it.
- [ ] **Step 3:** Run the whole E2E suite once: `show-when.spec.ts` and `group-rules.spec.ts` prove the refactors of Tasks 2 and 7. Record the real numbers for the report.
- [ ] **Step 4:** Commit: `test: conditional mandatory in the browser, on pages and in blocks`.

### Task 10: Docs and the final check

**Files:**
- Modify: `README.md` (section "Conditional mandatory" after "Conditional display": what it does; what is checked where — the marker and message in the browser, the refusal on the server for the backoffice, code, schedules and publish with descendants; with "show only when"; not with "hide for user groups"; languages; blocks; no bypass; the limits of the spec's "Known limits" and of corrections 3, 5 and 6; remove its row from "Planned rules"; the sentence under "Hide and read-only per user group" about what cannot be hidden)
- Modify: `docs/extending.md` (`mandatoryWhen` stored and effective under "What you can rely on" and "How the rules are stored"; the warnings; `changed`; under "Add a rule inside this package": `ConditionResolver`, `ConditionWarnings`, the second shared table, the two hide checks and which one a rule that hides must ask; that a feature of another package that hides a conditionally mandatory property does not lift the server's check)
- Modify: `CLAUDE.md` (status paragraph; "Where things are": `Mandatory` in Infrastructure, `src/mandatory-when`, `conditions/condition-editor.element.ts`, `mandatory-cases.json`, `mandatory-when.spec.ts`; "Things that bite": the decorator takes the last descriptor and resolves the rules lazily; Umbraco calls `IsPropertyValid` on itself; a second error on one JSON path is a 500; the block index counts cleaned, exposed blocks per pass; Umbraco skips invariant properties in blocks on the code path; `canHide` is not the check for user groups; the `propertyContext` manifest is registered again when property editor UIs change; the message type and who removes it; the Umbraco 18 differences of correction 11; anything else learned while building)
- Modify: `CONTRIBUTING.md` (Known limits; the tests paragraph), `docs/superpowers/specs/2026-12-25-13-umbraco-18-design.md` (one line per difference of correction 11), `docs/superpowers/specs/2026-12-25-08-conditional-mandatory-design.md` ("As built")

- [ ] **Step 1:** Write the docs.
- [ ] **Step 2:** From a clean state run and record: `npm ci && npm test && npm run build` (client); in `src`: `dotnet build` (0 warnings), `dotnet test`, `dotnet pack -c Release --output ../artifacts/nuget`, `pwsh ../.github/scripts/check-package.ps1 -PackageDirectory ../artifacts/nuget`, `pwsh ../.github/scripts/tests/check-package.tests.ps1`; `pwsh scripts/check-pending-model-changes.ps1` (expected: none, the rules are JSON).
- [ ] **Step 3:** Commit: `docs: conditional mandatory`.
- [ ] **Step 4:** Whole-branch review (superpowers:requesting-code-review) against the spec, its corrections and this plan; fix what it finds, test first. Report the real results. Do not push.
