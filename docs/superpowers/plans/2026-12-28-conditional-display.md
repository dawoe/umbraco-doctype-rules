# Conditional Display Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A property of a document type or element type is shown in the content editor only while another property of the same type has a matching value ("Show only when"), on pages, per language and inside blocks.

**Architecture:** A condition (`RuleCondition`: trigger key, comparison, value) is stored in `PropertyRules.showWhen` and saved with the document type. The server validates it, and a contributor turns it into a *resolved* condition in the effective rules (trigger alias, trigger kind, variation), leaving out every condition that must not apply. In the browser a feature evaluates the resolved conditions against the live values and gives deny decisions to the groundwork's `PropertyRuleApplier`. One evaluator exists in C# and in TypeScript; one JSON table of cases proves them equal.

**Tech Stack:** .NET 10, Umbraco 17, System.Text.Json, NUnit + Moq, Umbraco integration tests; TypeScript, Lit, Vitest; Playwright.

**Spec:** `docs/superpowers/specs/2026-12-25-07-conditional-display-design.md`. Also read: `docs/superpowers/specs/2026-12-27-05a-property-rules-groundwork-design.md` (its last two sections win), `docs/extending.md` ("Add a rule inside this package", "Rules on properties and blocks"), `CLAUDE.md` ("Things that bite").

## Global Constraints

- Tests first, in every task: write the test, see it fail, then the code.
- `dotnet build` in `src` ends with 0 warnings. StyleCop and `src/.editorconfig` apply. Every C# file starts with the licence header (copy it from a neighbouring file). Classes are `internal sealed` or `internal static`.
- Shared files (`PropertyRules.cs`, `EffectivePropertyRules.cs`, their models, `RuleModelMapper.cs`, `ConfigureSwaggerOptions.cs`, `UmbracoBuilderExtensions.cs`, `DocTypeRulesService.cs`, `ContentTypeSavedHandler.cs`, `src/manifests.ts`, `en.ts`, `property-key-references.ts`, `check-package.ps1`, README, `docs/extending.md`, `CLAUDE.md`, `CONTRIBUTING.md`): add small, local lines. Never reorder or reformat. Another session adds its own lines to the same files.
- Do not change the groundwork's shapes: `EffectiveRulesTarget`, `PropertyRuleApplier`, `ApplyEffectiveRules`, `IEffectiveRulesContributor`, `IRuleWarningProvider`, `HideEligibility`, `canHide`. Do not touch removing tabs and groups in the applier or the styling of the warnings list. If a change seems needed, stop and ask the product owner.
- The applier feature name is `ShowWhen`. Manifest aliases start with `DocTypeRules.`.
- Stored comparisons, exactly: `equals`, `notEquals`, `contains`, `notContains`, `isEmpty`, `isNotEmpty`. Trigger kinds, exactly: `boolean`, `text`, `number`, `list`, `other`.
- Conditional display is a tidy-screen feature, not access control: say so in README and `docs/extending.md`.
- Test site for this branch: `https://localhost:44402` (the other session uses 44401). Start it with `dotnet run --project test-sites/Website-V17 --launch-profile single-site --urls https://localhost:44402`; set `UMBRACO_URL=https://localhost:44402` in the E2E project's `.env` (not committed); for `npm run generate-client` set `$env:OPENAPI_URL = 'https://localhost:44402/umbraco/swagger/doctype-rules/swagger.json'`. Commit no port change. Stop only processes you started. Never touch `C:\forks\umbraco-doctype-rules\test-sites\Website-V17\umbraco\Data`.
- Never commit `.claude/`. Commit on the current branch after each task; do not push.
- Check Umbraco's source in `C:\forks\Umbraco-CMS-release-17.4.2\Umbraco-CMS-release-17.4.2` before guessing at an Umbraco API.

## Corrections to the spec, found while planning

Task 1 adds these to the spec as a section "Corrections from planning"; the plan follows them.

1. **The server resolves the condition, not the browser.** The spec lets the feature resolve the trigger key to an alias through the target's structure. The structure cannot give the trigger's *kind* (that needs the data type, which is loaded asynchronously), and compositions can arrive after the rules, so a hidden property could flash. Instead the contributor writes resolved conditions into the effective rules: `showWhen: [{ triggerAlias, kind, comparison, value?, variesByCulture?, triggerVariesByCulture? }]`. The first evaluation then needs nothing but the values.
2. **"The property is shown" is decided on the server.** A condition is left out of the effective rules when the property is mandatory, the trigger is gone, the comparison no longer fits the trigger's kind or the variation no longer fits. The browser shows a property without a condition. The warnings come from the same check.
3. **The feature needs the languages.** The groundwork's target does not say which languages a page has or which language a block is on. The feature's two contexts read that from Umbraco's own workspace contexts (`languages` of the document workspace, `variantId` of the block workspace). The target is not changed.
4. **Boolean is the exception to "an empty value never equals anything":** an empty toggle is off, so "is off" holds for it.
5. **A cycle through a composition cannot be saved** (a composition's rule cannot point at a property of the type that uses it), but it can exist after compositions are rearranged. The check still walks the type and its compositions.

## Review Focus

Each line has its test in the task named.

1. A trigger value in a shape the table does not list (a number in a text box, an object in a toggle, `NaN`, a list with one empty string): the evaluator answers and never throws (Tasks 1 and 2, cases `odd-*`).
2. A stored `showWhen` that is not usable JSON for this version (two conditions, an unknown comparison): the API answers 400 with a message, not 500 (Task 6).
3. The data type of the trigger changes after the rule was saved (dropdown becomes a media picker): the property is shown and a warning says why (Task 5).
4. A page opened in a second language whose trigger has no value yet in that language: the property follows the empty value, for that language only (Task 8).
5. The trigger is edited to the same value again and again, and the page switches documents while values change: no decision of the previous document stays, no subscription leaks (Task 8).

## File Structure

Server, `src/code`:

| File | Responsibility |
|---|---|
| `*.Core/Rules/RuleCondition.cs` | The stored condition. Shared with spec 8. |
| `*.Core/Rules/ConditionComparison.cs`, `ConditionComparisonConverter.cs` | The comparison enum and its name-only converter (pattern: `CreationMode.cs`, `CreationModeConverter.cs`). |
| `*.Core/Conditions/TriggerKind.cs`, `TriggerKindConverter.cs`, `TriggerKinds.cs` | Kind enum; kind of a property editor alias; comparisons per kind. |
| `*.Core/Conditions/ConditionEvaluator.cs` | Does a raw value satisfy a condition. |
| `*.Core/Conditions/ConditionCheck.cs` | Is a stored condition usable on this property of this type; one answer for validation, warnings and the contributor. Shared with spec 8. |
| `*.Core/Conditions/EffectiveCondition.cs` | The resolved condition of the effective rules. |
| `*.Core/Conditions/ShowWhenCycles.cs` | Finds a cycle of `showWhen` triggers. |
| `*.Infrastructure/Conditions/ShowWhenContributor.cs` | `IEffectiveRulesContributor`. |
| `*.Infrastructure/Conditions/ShowWhenWarningProvider.cs` | `IRuleWarningProvider`. |
| `*.BackOffice/Models/RuleConditionModel.cs`, `EffectiveConditionModel.cs` | API models. |

Client, `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/src`:

| File | Responsibility |
|---|---|
| `conditions/trigger-kinds.ts`, `conditions/condition-evaluator.ts` | The TypeScript copies of `TriggerKinds` and `ConditionEvaluator`. Shared with spec 8. |
| `show-when/show-when-feature.ts` | Plain class: effective rules + values + languages → decisions. |
| `show-when/show-when.context.ts` | The two feature contexts (page, block) that connect the feature to Umbraco. |
| `show-when/show-when-control.ts` | Plain functions for the control: trigger candidates, comparison choices, value input, options. |
| `show-when/show-when-editor.element.ts` | The "Show only when" box. |
| `show-when/manifests.ts` | The control and the two contexts. |

Tests: `src/test/condition-cases.json` (shared table); NUnit in `*.Infrastructure.Tests/Conditions`; integration in `*.Integration.Tests/ManagementApi/ShowWhenApiTests.cs` and `Rules/ContentTypeNotificationTests.cs`; Vitest next to each client file; Playwright in `tests/show-when.spec.ts`.

---

### Task 1: The condition model and the C# evaluator

**Files:**
- Modify: `docs/superpowers/specs/2026-12-25-07-conditional-display-design.md` (status line: "approved, being built"; append "Corrections from planning" with the five points above)
- Create: `src/test/condition-cases.json`
- Create: `src/code/*.Core/Rules/RuleCondition.cs`, `ConditionComparison.cs`, `ConditionComparisonConverter.cs`
- Create: `src/code/*.Core/Conditions/TriggerKind.cs`, `TriggerKindConverter.cs`, `TriggerKinds.cs`, `ConditionEvaluator.cs`
- Modify: `src/test/*.Infrastructure.Tests/*.csproj` (copy the JSON to the output: `<Content Include="..\condition-cases.json" Link="condition-cases.json" CopyToOutputDirectory="PreserveNewest" />`)
- Test: `src/test/*.Infrastructure.Tests/Conditions/ConditionEvaluatorTests.cs`, `TriggerKindsTests.cs`

**Interfaces — Produces:**

```csharp
namespace Umbraco.Community.DocTypeRules.Core.Rules;
internal enum ConditionComparison { Equals, NotEquals, Contains, NotContains, IsEmpty, IsNotEmpty }
// names "equals", "notEquals", "contains", "notContains", "isEmpty", "isNotEmpty", each set with [EnumMember] and [JsonStringEnumMemberName]
internal sealed class RuleCondition
{
    [JsonRequired] public Guid Trigger { get; set; }
    [JsonRequired, JsonConverter(typeof(ConditionComparisonConverter))] public ConditionComparison Comparison { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Value { get; set; }
}

namespace Umbraco.Community.DocTypeRules.Core.Conditions;
internal enum TriggerKind { Boolean, Text, Number, List, Other }   // names "boolean", "text", "number", "list", "other"
internal static class TriggerKinds
{
    public static TriggerKind Of(string? propertyEditorAlias);
    public static IReadOnlyList<ConditionComparison> Comparisons(TriggerKind kind);
    public static bool NeedsValue(ConditionComparison comparison);   // false for IsEmpty and IsNotEmpty
}
internal static class ConditionEvaluator
{
    public static bool Evaluate(TriggerKind kind, object? raw, ConditionComparison comparison, string? value);
}
```

Decisions the tests pin:

- `TriggerKinds.Of`: `Umbraco.TrueFalse` → Boolean; `Umbraco.TextBox`, `Umbraco.TextArea`, `Umbraco.RadioButtonList`, `Umbraco.EmailAddress` → Text; `Umbraco.Integer`, `Umbraco.Decimal` → Number; `Umbraco.DropDown.Flexible`, `Umbraco.CheckBoxList`, `Umbraco.Tags` → List; anything else, `null` included → Other. Use `Constants.PropertyEditors.Aliases`.
- `Comparisons`: Boolean → `Equals`; Text and Number → `Equals, NotEquals, IsEmpty, IsNotEmpty`; List → `Contains, NotContains, IsEmpty, IsNotEmpty`; Other → `IsEmpty, IsNotEmpty`.
- `Evaluate` accepts `raw` as `null`, `string`, `bool`, any numeric primitive, `JsonElement`, or a non-string `IEnumerable` (a list of options). A `JsonElement` is read by its value kind. It never throws; a comparison that is not in `Comparisons(kind)` answers `false`.
- The evaluation rules of the spec's "Evaluation" section, with correction 4. Text comparison: `string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase)`. Number: `decimal.TryParse(…, NumberStyles.Float, CultureInfo.InvariantCulture, …)`; a raw or stored value that does not parse equals nothing. List from a string: starts with `[` → JSON array, else split on `,`; entries trimmed, blank ones dropped. Other, empty: `null`, white space, `[]`, `{}`, `"[]"`, `"{}"`, an object (or a string holding one) with a `contentData` array that is empty, or with a `date` member that is `null` or blank.

`condition-cases.json` is an array of `{ "name", "kind", "comparison", "value", "browser", "stored", "expected" }`. `browser` is the value as the backoffice holds it, `stored` as `IProperty.GetValue` gives it; `value` is absent for `isEmpty`/`isNotEmpty`. Both evaluators run both raws of every case. Write at least these, by name prefix:

| Prefix | Cases |
|---|---|
| `boolean-` | on: `true`/`1`, `"1"`/`"1"`, `"true"`/`"true"`; off: `false`/`0`, `null`/`null`, `""`/`""`; each with value `true` and with value `false` |
| `text-` | `"abc"` equals `abc`; `" ABC "` equals `abc`; `"abd"` does not; `notEquals`; `null`, `""`, `"   "` are empty, satisfy `notEquals abc`, do not satisfy `equals` anything, including `equals ""` |
| `number-` | `1`/`1` equals `1`; `1.0`/`"1.0"` equals `1`; `0` is not empty and equals `0`; `null` is empty; `"x"` equals nothing; value `"1,5"` equals nothing |
| `list-` | `["a","b"]`/`"[\"a\",\"b\"]"` contains `a`, not `A`, not `c`; `"a,b"` contains `b`; `[]`/`"[]"`, `null`, `[""]` are empty and satisfy `notContains a`; a single string `"a"` contains `a` |
| `other-` | empty: `null`, `""`, `[]`/`"[]"`, `{}`/`"{}"`, `{"contentData":[],"layout":{}}` (both as object and string), `{"date":null}`; not empty: `"x"`, `[{"a":1}]`, `{"contentData":[{}]}`, `{"date":"2026-01-01"}`, `0`, `false` |
| `odd-` | number `5` in kind text equals `5`; object `{}` in kind boolean is off; `"NaN"` in kind number equals nothing; comparison `contains` on kind text → `false`; comparison `equals` on kind other → `false` |

- [ ] **Step 1:** Add "Corrections from planning" to the spec and set its status line.
- [ ] **Step 2:** Write `condition-cases.json` and the two NUnit test classes. `ConditionEvaluatorTests` reads the file from `TestContext.CurrentContext.TestDirectory`, yields one `TestCaseData` per case and raw (`SetName("{name} ({browser|stored})")`), passes the `JsonElement` as `raw`, and asserts `expected`. Add two tests that pass CLR values directly: `Evaluate(TriggerKind.Boolean, 1, Equals, "true")` is `true`; `Evaluate(TriggerKind.List, new[] { "a", "b" }, Contains, "b")` is `true`. `TriggerKindsTests` has one case per alias above and per kind's comparison list.
- [ ] **Step 3:** Run `dotnet test src --filter "FullyQualifiedName~Conditions"`. Expected: does not compile.
- [ ] **Step 4:** Write the enums, converters, `RuleCondition`, `TriggerKinds`, `ConditionEvaluator`.
- [ ] **Step 5:** Run the same filter. Expected: all pass. Run `dotnet build src`. Expected: 0 warnings.
- [ ] **Step 6:** Commit: `feat: condition model and evaluator for conditional display`.

### Task 2: The TypeScript evaluator

**Files:**
- Create: `src/conditions/trigger-kinds.ts`, `src/conditions/condition-evaluator.ts`
- Test: `src/conditions/trigger-kinds.test.ts`, `src/conditions/condition-evaluator.test.ts`

**Interfaces — Produces:**

```ts
// trigger-kinds.ts
export type TriggerKind = 'boolean' | 'text' | 'number' | 'list' | 'other';
export type ConditionComparison = 'equals' | 'notEquals' | 'contains' | 'notContains' | 'isEmpty' | 'isNotEmpty';
export function triggerKindOf(propertyEditorSchemaAlias: string | undefined): TriggerKind;
export function comparisonsOf(kind: TriggerKind): ConditionComparison[];
export function needsValue(comparison: ConditionComparison): boolean;
// condition-evaluator.ts
export function evaluateCondition(kind: TriggerKind, raw: unknown, comparison: ConditionComparison, value?: string | null): boolean;
```

Same decisions as Task 1. Number parsing: a string must match `/^\s*[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?\s*$/` before `Number()` (so `"1,5"`, `""`, `"NaN"`, `"0x10"` do not parse, as in C#). Text comparison lowercases with `toLowerCase()` after `trim()`. After Task 6 regenerates the client, these two types stay here: the generated ones are structurally the same and a test in Task 6 asserts it at compile time.

- [ ] **Step 1:** Write the tests. `condition-evaluator.test.ts` reads `src/test/condition-cases.json` with `readFileSync` (path from `import.meta.url`, five levels up to `src`, then `test/condition-cases.json`), and runs `it.each` over every case and both raws. `trigger-kinds.test.ts` mirrors `TriggerKindsTests`.
- [ ] **Step 2:** Run `npm test -- conditions` in the client folder. Expected: fails, modules missing.
- [ ] **Step 3:** Write both modules.
- [ ] **Step 4:** Run `npm test -- conditions`. Expected: all pass, same number of table cases as NUnit ran.
- [ ] **Step 5:** Commit: `feat: client evaluator for conditions, proven against the shared cases`.

### Task 3: `showWhen` in the stored rules and the API

**Files:**
- Modify: `*.Core/Rules/PropertyRules.cs`, `*.BackOffice/Models/PropertyRulesModel.cs`, `*.BackOffice/Models/RuleModelMapper.cs`
- Create: `*.BackOffice/Models/RuleConditionModel.cs`
- Test: `*.Infrastructure.Tests/Rules/RuleSetSerializerTests.cs`, `*.BackOffice.Tests/RuleModelMapperTests.cs`

**Interfaces — Produces:**

```csharp
// PropertyRules and PropertyRulesModel, the same member on both:
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public List<RuleCondition>? ShowWhen { get; set; }        // List<RuleConditionModel>? on the model
// PropertyRules.IsEmpty: this.ShowWhen is null && (Extra is null or empty)
// RuleConditionModel: Trigger, Comparison, Value — same attributes as RuleCondition
```

- [ ] **Step 1:** Tests. Serializer: `{"properties":{"<key>":{"showWhen":[{"trigger":"<guid>","comparison":"equals","value":"abc"}]}}}` round-trips to the same JSON; `ShowWhen` is typed and `Extra` is null; a section with only `ShowWhen` has `IsEmpty == false`; `"comparison":"sometimes"` and `"comparison":0` throw `JsonException`; a condition without `trigger` throws. Mapper: `ToRules` and `ToResponse` keep trigger, comparison and value, and keep `null` as `null`.
- [ ] **Step 2:** Run both test classes. Expected: fail.
- [ ] **Step 3:** Add the member, `IsEmpty`, the model and the two mapper lines (`ToRules` properties, `ToModels` for `PropertyRules`).
- [ ] **Step 4:** Run both test classes. Expected: pass. `dotnet build src`: 0 warnings.
- [ ] **Step 5:** Commit: `feat: store showWhen on a property and carry it through the API models`.

### Task 4: Validation on save

**Files:**
- Create: `*.Core/Conditions/ConditionCheck.cs`, `*.Core/Conditions/ShowWhenCycles.cs`
- Modify: `*.Infrastructure/Rules/DocTypeRulesService.cs` (`Normalize`, `SaveAsync`, `Validate`)
- Test: `*.Infrastructure.Tests/Conditions/ConditionCheckTests.cs`, `ShowWhenCyclesTests.cs`, `*.Infrastructure.Tests/Rules/DocTypeRulesServiceTests.cs`

**Interfaces — Produces:**

```csharp
internal enum ConditionProblem
{
    None, TriggerMissing, TriggerIsProperty, ComparisonNotAllowed, ValueMissing, ValueNotExpected, ValueNotANumber,
    ValueNotABoolean, PropertyVariesBySegment, TriggerVariesBySegment, TriggerVariesByCulture,
}
internal static class ConditionCheck
{
    // property: the controlled one. contentType: the type the check is for (owner on save, the open type for effective rules).
    public static ConditionProblem Check(IContentType contentType, IPropertyType property, RuleCondition condition);
    public static IPropertyType? FindTrigger(IContentType contentType, RuleCondition condition);   // in CompositionPropertyTypes
    public static bool VariesByCulture(IContentType contentType, IPropertyType property);          // both vary by culture
    public static string Message(ConditionProblem problem, string rule, IPropertyType property, IPropertyType? trigger);
}
internal static class ShowWhenCycles
{
    // edges: property key → trigger keys. Returns the keys of the first cycle found from any of `from`, start repeated at the end; null without one.
    public static IReadOnlyList<Guid>? Find(IEnumerable<Guid> from, IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> edges);
}
```

Decisions:

- Order of `Check`: trigger missing → trigger is the property → property varies by segment → trigger varies by segment → `TriggerVariesByCulture` (the trigger varies by culture for this type and the property does not) → comparison not in `Comparisons(kind)` → value missing when needed → value present when not needed → kind Number and value does not parse → kind Boolean and value is not `true` or `false`.
- Messages (`rule` is `Show only when`), each ends with a full stop and names aliases in single quotes:
  - `Show only when on 'b': the property it depends on does not exist on this document type or its compositions.`
  - `Show only when on 'b': a property cannot depend on itself.`
  - `Show only when on 'b': a property that varies by segment cannot have this rule.`
  - `Show only when on 'b': 'a' varies by segment and cannot be used.`
  - `Show only when on 'b': 'a' varies by language and 'b' does not, so there is no single value to look at.`
  - `Show only when on 'b': 'contains' cannot be used with 'a'.`
  - `Show only when on 'b': the comparison needs a value.` / `… the comparison takes no value.` / `… 'x' is not a number.` / `… the value must be true or false.`
  - Exactly one condition: `Show only when on 'b': exactly one condition is supported.`
  - Cycle: `Show only when: 'a' depends on 'b', which depends on 'a'. These properties would hide each other.` (for a longer cycle: `'a' depends on 'b', which depends on 'c', which depends on 'a'.`)
- `Normalize`: an empty `ShowWhen` list becomes `null`.
- `SaveAsync`: when any property section has `ShowWhen`, load the stored rules of `contentType.CompositionKeys()` with `store.GetManyAsync` before `Validate`, for the cycle's edges; the edges of the type's own properties come from the rules being saved. A rule for a key that is not a property of the type already has its own error; skip it here.

- [ ] **Step 1:** Tests. `ConditionCheckTests`: one test per `ConditionProblem` and one for `None`, with mocked `IContentType`/`IPropertyType` (see `HideEligibilityTests` for the mocking style); a trigger on a composition is found; a property that varies by culture with an invariant trigger is `None`; both varying by culture is `None`; a composition property that varies by culture on an invariant type counts as invariant. `ShowWhenCyclesTests`: no edges → null; `a→b` → null; `a→b, b→a` → `[a, b, a]`; `a→b, b→c, c→a`; a cycle not reachable from `from` → null; self edge → `[a, a]`. Service tests: each refusal gives `SaveRulesStatus.Invalid` with exactly its message and nothing is stored; two conditions refused; a valid rule is stored; `showWhen: []` is stored as absent; a cycle `a→b` (being saved) + `b→a` (being saved) is refused with the message that names both aliases; a cycle through a composition's stored rule is refused; a save without `showWhen` does not call `GetManyAsync`.
- [ ] **Step 2:** Run `dotnet test src --filter "FullyQualifiedName~Conditions|FullyQualifiedName~DocTypeRulesServiceTests"`. Expected: fail.
- [ ] **Step 3:** Write `ConditionCheck`, `ShowWhenCycles`, and the service changes. Keep the service change to: one line in `Normalize`, the load in `SaveAsync`, one `errors.AddRange(...)` in `Validate` that calls a new private method `ValidateShowWhen`.
- [ ] **Step 4:** Run the filter again. Expected: pass. `dotnet build src`: 0 warnings.
- [ ] **Step 5:** Commit: `feat: validate showWhen on save, cycles included`.

### Task 5: Effective rules, warnings and clean-up

**Files:**
- Create: `*.Core/Conditions/EffectiveCondition.cs`, `*.BackOffice/Models/EffectiveConditionModel.cs`
- Create: `*.Infrastructure/Conditions/ShowWhenContributor.cs`, `ShowWhenWarningProvider.cs`
- Modify: `*.Core/Rules/EffectivePropertyRules.cs`, `*.BackOffice/Models/EffectivePropertyRulesModel.cs`, `RuleModelMapper.cs` (`ToModel(EffectiveRules)`), `*.BackOffice/Configuration/ConfigureSwaggerOptions.cs` (add `typeof(EffectiveConditionModel)` to `SectionModels`), `*.Infrastructure/Extensions/UmbracoBuilderExtensions.cs` (new private `AddConditionalDisplay`, called last in `AddDocTypeRules`), `*.Infrastructure/Rules/ContentTypeSavedHandler.cs`
- Modify: `.github/scripts/check-package.ps1` only if a new assembly were added (none is)
- Test: `*.Infrastructure.Tests/Conditions/ShowWhenContributorTests.cs`, `ShowWhenWarningProviderTests.cs`, `*.Infrastructure.Tests/Rules/ContentTypeHandlerTests.cs`, `*.BackOffice.Tests/RuleModelMapperTests.cs`

**Interfaces — Consumes:** `ConditionCheck`, `TriggerKinds`, `RuleCondition` (Tasks 1, 4).

**Interfaces — Produces:**

```csharp
internal sealed class EffectiveCondition          // EffectiveConditionModel has the same members and attributes
{
    public string TriggerAlias { get; set; } = string.Empty;
    [JsonConverter(typeof(TriggerKindConverter))] public TriggerKind Kind { get; set; }
    [JsonConverter(typeof(ConditionComparisonConverter))] public ConditionComparison Comparison { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Value { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool VariesByCulture { get; set; }          // the controlled property
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool TriggerVariesByCulture { get; set; }
}
// EffectivePropertyRules and its model:
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<EffectiveCondition>? ShowWhen { get; set; }
```

Decisions:

- Contributor: for every stored property section in `context.Properties` with `ShowWhen`, find the property in `context.ContentType.CompositionPropertyTypes`. Skip when it is not found, when `!HideEligibility.CanHide(property)`, or when any condition's `ConditionCheck.Check(context.ContentType, property, condition)` is not `None`. Otherwise set `ShowWhen` on the effective entry (create the entry when there is none). It never changes `context.Properties`.
- Warning codes and messages (all with `PropertyKey`):
  - `showWhen.mandatory`: `"Show only when" is ignored: the property is mandatory.`
  - `showWhen.triggerMissing`: `"Show only when" is ignored: the property it depends on no longer exists.`
  - `showWhen.comparison`: `"Show only when" is ignored: 'contains' can no longer be used with 'a'. Its property editor changed.`
  - `showWhen.variation`: `"Show only when" is ignored: 'a' varies by language or segment in a way this property does not.` (the three variation problems)
  - Any other problem: `showWhen.invalid` with `ConditionCheck.Message`.
  - One warning per property: mandatory first, then the first problem.
- Clean-up in `ContentTypeSavedHandler` (it gets `IContentTypeService` as a constructor parameter): besides its own pruning, for every saved type and every type that has it among `CompositionKeys()` (`contentTypeService.GetAll()`), remove `ShowWhen` from each property section whose trigger is not in that type's `CompositionPropertyTypes`; save the set when it changed, and log a warning: `Doctype Rules: removed "show only when" from property {PropertyKey} of document type {DocumentTypeKey}: the property it depended on is gone.` The existing try/catch-and-log behaviour covers the new work; a failing `GetAll` must not stop the pruning of the saved types themselves.

- [ ] **Step 1:** Tests. Contributor: a valid rule gives `TriggerAlias`, `Kind`, `Comparison`, `Value`; `VariesByCulture`/`TriggerVariesByCulture` for the four variation combinations that are valid; skipped for a mandatory property, a missing trigger, a comparison that no longer fits (trigger's editor alias changed to `Umbraco.MediaPicker3`, stored `contains`), a trigger that started to vary by culture; a rule of a composition's property is applied for the type that uses it; the stored section object is the same instance and unchanged afterwards. Warning provider: one test per code; no warning for a valid rule; mandatory wins over a second problem. Handler: trigger removed from the type → rule removed and set saved, warning logged; trigger removed from a composition → the rule on the type that uses it is removed; a rule whose trigger still exists stays and nothing is saved; `GetAll` throwing still prunes the saved type's removed properties. Mapper: `ShowWhen` of the effective rules maps member for member.
- [ ] **Step 2:** Run `dotnet test src --filter "FullyQualifiedName~ShowWhen|FullyQualifiedName~ContentTypeHandlerTests|FullyQualifiedName~RuleModelMapperTests"`. Expected: fail.
- [ ] **Step 3:** Write the code; register `AddSingleton<IEffectiveRulesContributor, ShowWhenContributor>()` and `AddSingleton<IRuleWarningProvider, ShowWhenWarningProvider>()`.
- [ ] **Step 4:** Run the filter, then `dotnet test src` (everything but the integration tests' SQL Server cases). Expected: pass. `dotnet build src`: 0 warnings.
- [ ] **Step 5:** Commit: `feat: effective showWhen, its warnings and clean-up when a trigger is removed`.

### Task 6: Integration tests and the generated client

**Files:**
- Create: `src/test/*.Integration.Tests/ManagementApi/ShowWhenApiTests.cs` (derive from `RulesApiTestBase`)
- Modify: `src/test/*.Integration.Tests/Rules/ContentTypeNotificationTests.cs`
- Regenerate: `src/code/*.BackOffice.Client/src/api/*`
- Test: `src/code/*.BackOffice.Client/src/conditions/trigger-kinds.test.ts` (one compile-time assertion)

- [ ] **Step 1:** Write the integration tests:
  - `PUT` then `GET /document-type/{key}` returns `showWhen` as sent; `GET` contains neither `triggerAlias` nor `kind`.
  - `PUT` with a trigger of another document type → 400 with the "does not exist" message; with two conditions → 400; with `"comparison":"sometimes"` → 400, not 500; with a cycle → 400 and the message names both aliases.
  - `GET /effective` for a type that uses a composition whose property has a rule: `showWhen[0]` has `triggerAlias`, `kind`, `comparison`, `value`; no `trigger`.
  - `GET /effective` after the controlled property was made mandatory: no `showWhen`, `canHide: false`; `GET /document-type/{key}` has the warning `showWhen.mandatory`.
  - OpenAPI document (`/umbraco/swagger/doctype-rules/swagger.json`): `showWhen` is not in `required` of `PropertyRulesModel` and `EffectivePropertyRulesModel`; `variesByCulture` and `triggerVariesByCulture` are not in `required` of `EffectiveConditionModel`; `ConditionComparison` and `TriggerKind` list the names of Global Constraints.
  - `ContentTypeNotificationTests`: deleting the trigger property and saving the type removes the rule; the same when the trigger is on a composition.
- [ ] **Step 2:** Run `dotnet test src --filter "FullyQualifiedName~ShowWhenApiTests|FullyQualifiedName~ContentTypeNotificationTests"`. Expected: pass, or a failure that shows a real gap in Tasks 3–5; fix it there, with a unit test first.
- [ ] **Step 3:** Build the client (`npm ci && npm run build`), start the test site on 44402 in the background, wait until `https://localhost:44402/umbraco/swagger/doctype-rules/swagger.json` answers, then in the client folder: `$env:NODE_TLS_REJECT_UNAUTHORIZED='0'; $env:OPENAPI_URL='https://localhost:44402/umbraco/swagger/doctype-rules/swagger.json'; npm run generate-client`. Expected: `src/api/types.gen.ts` gains `RuleConditionModel`, `EffectiveConditionModel`, `ConditionComparison`, `TriggerKind`, and `showWhen?` on both property models; no dev-machine URL in the diff. Stop the site.
- [ ] **Step 4:** In `trigger-kinds.test.ts` add a type-level test that the hand-written `TriggerKind` and `ConditionComparison` and the generated ones are mutually assignable (`expectTypeOf<A>().toEqualTypeOf<B>()`). Run `npm test`. Expected: pass.
- [ ] **Step 5:** Commit: `test: showWhen through the API; regenerate the client`.

### Task 7: The "Show only when" control

**Files:**
- Create: `src/show-when/show-when-control.ts`, `show-when-editor.element.ts`, `manifests.ts`
- Modify: `src/manifests.ts` (append `...showWhenManifests`), `src/rules/property-key-references.ts` (one entry), `src/localization/en.ts` (keys `showWhen*`), `.github/scripts/check-package.ps1` and `.github/scripts/tests/check-package.tests.ps1` (`show-when-editor.element-????????.js`)
- Test: `src/show-when/show-when-control.test.ts`, `src/show-when/manifests.test.ts`, `src/rules/rules-draft.test.ts`

**Interfaces — Consumes:** `triggerKindOf`, `comparisonsOf`, `needsValue` (Task 2); `UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT` (`getProperty`, `setProperty`); `observePropertyMandatory`; `<doc-type-rules-not-available>`.

**Interfaces — Produces:**

```ts
// show-when-control.ts
export type StoredCondition = { trigger: string; comparison: ConditionComparison; value?: string | null };
export type TriggerProperty = { unique: string; alias: string; name: string; variesByCulture: boolean; variesBySegment: boolean; dataTypeUnique?: string };
export function readShowWhen(section: Record<string, unknown>): StoredCondition | undefined;        // first item of a well-formed list
export function writeShowWhen(condition: StoredCondition | undefined): { showWhen: StoredCondition[] | undefined };
export function triggerCandidates(property: Pick<TriggerProperty, 'unique' | 'variesByCulture' | 'variesBySegment'>, all: TriggerProperty[]): TriggerProperty[];
export type ComparisonChoice = { key: string; label: string; comparison: ConditionComparison; value?: string };   // label is a localization key
export function comparisonChoices(kind: TriggerKind): ComparisonChoice[];
export function choiceOf(kind: TriggerKind, condition: StoredCondition | undefined): ComparisonChoice | undefined;
export type ValueInput = 'none' | 'text' | 'number' | 'options';
export function valueInputOf(kind: TriggerKind, comparison: ConditionComparison): ValueInput;
export type TriggerOption = { value: string; label: string; missing?: true };
export function optionsOf(dataTypeValues: Array<{ alias: string; value?: unknown }> | undefined, stored?: string | null): TriggerOption[];
```

Decisions:

- `triggerCandidates`: never the property itself; nothing when the property varies by segment; no trigger that varies by segment; no trigger that varies by culture when the property does not. Order as given.
- `comparisonChoices('boolean')`: two choices, `on` (`equals`, value `true`) and `off` (`equals`, value `false`); for the other kinds one per comparison of `comparisonsOf`, key = the comparison.
- `valueInputOf`: `none` for boolean and for comparisons that need no value; `text` for text, `number` for number, `options` for list.
- `optionsOf` reads the data type value with alias `items`: `string[]` or `{ name, value }[]` (label = `name`). A `stored` value that is not among them is appended with `missing: true`. When the data type has no usable `items` (tags), it returns `[]` and the element falls back to a text input.
- Key reference: `read` gives the `trigger` of each item of `showWhen`; `rewrite` returns a new section with replaced triggers and leaves a section without `showWhen`, or with a malformed one, as it is (same object).
- The element (`doc-type-rules-show-when-editor`, alias `DocTypeRules.PropertyEditor.ShowWhen`, weight 200, lazy `element: () => import(...)`): a `uui-box` with headline "Show only when"; rows "Property" (`uui-select`, first option "None"), "Is", "Value"; a "Remove" button when a rule exists. Properties come from `UMB_CONTENT_TYPE_WORKSPACE_CONTEXT` (`.passContextAliasMatches()`, as `in-document-type.condition.ts` does): observe the structure's content types and flatten their `properties`. The property's own live `variesByCulture`/`variesBySegment` and mandatory state come from `UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT.data`. The trigger's data type is loaded with `UmbDataTypeDetailRepository.requestByUnique` when a trigger is chosen and kept per unique; while it loads, "Is" and "Value" are disabled. Choosing another trigger keeps the comparison and value only when the kind is the same. Nothing is written until trigger and comparison are chosen and a needed value is there; clearing the trigger removes the rule. When the property is mandatory, the box shows only `<doc-type-rules-not-available>` and writes nothing. A stored trigger that is not among the candidates stays selected, shown as "(not available)". `data-mark` attributes for the tests: `dtr-show-when`, `dtr-show-when-trigger`, `dtr-show-when-comparison`, `dtr-show-when-value`, `dtr-show-when-remove`.
- Texts: `showWhenHeadline: 'Show only when'`, `showWhenDescription: 'The property is shown only while another property of this type has the value below. It keeps its value while hidden. This tidies the screen; it is not access control.'`, `showWhenProperty: 'Property'`, `showWhenNone: 'None'`, `showWhenIs: 'Is'`, `showWhenValue: 'Value'`, `showWhenRemove: 'Remove'`, `showWhenNoLongerOption: '{0} (no longer an option)'`, `showWhenNotAvailable: '{0} (not available)'`, and one per choice: `showWhenOn: 'is on'`, `showWhenOff: 'is off'`, `showWhenEquals: 'equals'`, `showWhenNotEquals: 'does not equal'`, `showWhenContains: 'contains'`, `showWhenNotContains: 'does not contain'`, `showWhenIsEmpty: 'is empty'`, `showWhenIsNotEmpty: 'is not empty'`.

- [ ] **Step 1:** Tests. `show-when-control.test.ts`: each function, each rule above (candidates for the four variation cases; choices per kind; `choiceOf` maps `equals`/`true` to `on`; value input per kind and comparison; options from both shapes, a missing stored option, no `items`; `readShowWhen` of `{}`, of a non-array, of an item without a trigger → `undefined`; `writeShowWhen(undefined)` gives `{ showWhen: undefined }`). `rules-draft.test.ts`: with the real `propertyKeyReferences`, a rule on an unsaved property that points at an unsaved trigger points at the trigger's final key after `rekey`. `manifests.test.ts`: the control's alias and type; follow `src/creation/manifests.test.ts`.
- [ ] **Step 2:** Run `npm test -- show-when rules-draft`. Expected: fail.
- [ ] **Step 3:** Write the plain module, the key reference, the texts, the element and the manifest; add the chunk to the package check and its test.
- [ ] **Step 4:** Run `npm test` and `npm run build`. Expected: pass; the build lists `show-when-editor.element-*.js`. Run `pwsh .github/scripts/tests/check-package.tests.ps1`. Expected: pass.
- [ ] **Step 5:** Commit: `feat: the "Show only when" box in the property settings`.

### Task 8: The feature in the content editor

**Files:**
- Create: `src/show-when/show-when-feature.ts`, `src/show-when/show-when.context.ts`
- Modify: `src/show-when/manifests.ts`
- Test: `src/show-when/show-when-feature.test.ts`, `src/show-when/show-when.context.test.ts`, `src/show-when/manifests.test.ts`

**Interfaces — Consumes:** `evaluateCondition` (Task 2); `EffectiveRules` with `properties[key].showWhen` (Task 6); `EffectiveRulesTarget` (`part`, `getValue`, `observeValue`, `applier.set`); `UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT` and `UMB_DOCTYPE_BLOCK_RULES_CONTEXT` (`onApply`).

**Interfaces — Produces:**

```ts
// show-when-feature.ts
export const SHOW_WHEN_FEATURE = 'ShowWhen';
/** What the feature needs of a target; `EffectiveRulesTarget` has it. */
export type ShowWhenTarget = Pick<EffectiveRulesTarget, 'part' | 'getValue' | 'observeValue'> & { applier: Pick<PropertyRuleApplier, 'set'> };
export class ShowWhenFeature {
  /** cultures: for a page every language it can have; for a block the one language it is on, or none when it is invariant. */
  constructor(cultures: Observable<readonly string[]>);
  apply(rules: EffectiveRules | undefined, target: ShowWhenTarget): void;   // the onApply callback
  destroy(): void;
}
// show-when.context.ts
export class DocTypeRulesShowWhenDocumentContext extends UmbControllerBase {}
export class DocTypeRulesShowWhenBlockContext extends UmbControllerBase {}
```

Decisions:

- `apply` keeps state per target (a `Map`), as `hide-probe.js` does. Every call first ends the target's subscriptions. Without rules, or without any `showWhen` in them, it calls `applier.set('ShowWhen', [])` and stops.
- Otherwise it subscribes to `cultures` and to `target.observeValue(triggerAlias, culture)` for every trigger and culture it reads, and on every emission computes all decisions of the target from `target.getValue` and calls `set` once. Subscribing emits at once, so the first `set` happens inside `apply`: assert that. While the subscriptions of one `apply` are being made, compute once at the end, not once per subscription.
- Decisions. Page (`part === 'document'`): for a condition with `variesByCulture`, one per culture `c` whose trigger value (`triggerVariesByCulture ? c : null`) does not satisfy it: `{ propertyKey, culture: c, view: false }`; otherwise one without a culture, on the invariant trigger value. Block: one per property without a culture; the trigger value is read with the block's culture when `triggerVariesByCulture` and there is one, else `null`.
- More than one condition in `showWhen`: all must hold.
- `destroy` ends every subscription and calls no `set` (the guards may be gone).
- Contexts: each consumes its rules context, calls `onApply((rules, target) => feature.apply(rules, target))`, unregisters on context change and in `destroy`, like `hide-probe.js`. The document one feeds `cultures` from `UMB_DOCUMENT_WORKSPACE_CONTEXT.languages` (their `unique`); the block one from `UMB_BLOCK_WORKSPACE_CONTEXT.variantId` (`culture` → `[culture]`, or `[]`). Check both members in Umbraco's source for 17.0 and 17.4 before use. In `destroy`, call `super.destroy()` before destroying a state.
- Manifests: two `workspaceContext` entries, `DocTypeRules.WorkspaceContext.ShowWhen.Document` (`Umb.Workspace.Document`) and `DocTypeRules.WorkspaceContext.ShowWhen.Block` (`Umb.Workspace.Block`), `api:` the class itself with the comment the groundwork uses. They are part of `entry-point.js`; no new chunk for the package check.

- [ ] **Step 1:** Tests for the feature, with a fake target (a `values` state behind `getValue`/`observeValue`, an applier that records `set` calls) and a cultures state:
  - a toggle that is off → `set('ShowWhen', [{ propertyKey, view: false }])` before `apply` returns; switching it on → `set('ShowWhen', [])`; off again → hidden again;
  - the trigger has no value at all at `apply` → hidden for `equals true`, shown for `equals false`;
  - text `" ABC "` satisfies `equals abc`;
  - a property and trigger that vary by culture, cultures `['en-US', 'da']`, trigger on in `en-US` only → one decision with `culture: 'da'`; a third culture added later → a decision for it too;
  - a property that varies with an invariant trigger → one decision per culture;
  - block part with culture `['da']` and a varying trigger reads the `da` value; with `[]` reads the invariant one; decisions have no culture;
  - rules without `showWhen` → `set('ShowWhen', [])`; `undefined` rules after rules → `set('ShowWhen', [])` and a later value change calls nothing;
  - a second `apply` for the same target with other rules: a change of the old trigger calls nothing;
  - two targets (content and settings) keep apart;
  - the same value emitted again makes no difference to the decisions; after `destroy` nothing is called;
  - a chain A→B→C: C follows B's value while B is hidden.
  Context tests with mocked Umbraco modules (pattern: `effective/block-rules.context.test.ts`): registers `onApply`, unregisters when the context goes, passes languages and the block's culture on.
- [ ] **Step 2:** Run `npm test -- show-when`. Expected: fail.
- [ ] **Step 3:** Write the feature, the contexts and the manifests.
- [ ] **Step 4:** Run `npm test` and `npm run build`. Expected: pass.
- [ ] **Step 5:** Commit: `feat: show and hide properties in the content editor as their trigger changes`.

### Task 9: Browser tests

**Files:**
- Create: `src/test/*.E2E/tests/show-when.spec.ts`
- Modify: `src/test/*.E2E/tests/helpers.ts` (locators for the box by its `data-mark`s; `Backend.findDataType(name)` for Umbraco's own "True/false", "Dropdown" and "Multi URL Picker"; a dropdown data type with options `Red`, `Green`; a helper that sets a rule through `putRules`)

Rebuild the client and restart the site on 44402 before running (chunk names changed). Import `test` from `helpers.ts`. Check absence only after `waitForEffectiveRules` or after something visible proves the rules arrived. Each document type needs at least one property that is always shown.

- [ ] **Step 1:** Write the tests:
  1. Page, toggle → link picker: opened with the toggle off, the link picker is never rendered (`recordProperties`: attached 0); on → visible without a save; off → gone.
  2. Page, textbox: `abc` shows, ` ABC ` shows, `abd` hides.
  3. Page, dropdown: `Red` shows one property, `Green` another.
  4. Value kept: fill the dependent textbox, hide it, save, reload, show it again → the value is there.
  5. Two languages in split view: each side follows its own toggle.
  6. Block list, inline, and 7. block in its dialog: toggle → textbox, including first load without the textbox, and on/off five times.
  8. Document type editor: configure the rule through the box (toggle trigger, "is on"), save, reopen → still set; the stored rule is `[{ trigger, comparison: 'equals', value: 'true' }]`.
  9. A new, unsaved property with a new, unsaved trigger, rule set, saved in one go → the stored trigger is the trigger's final key.
  10. A cycle made in the editor: the save shows the notification with both aliases.
  11. A mandatory property shows "Not available for a mandatory property." in place of the box.
  12. An element type's property has the box (opened from the element type's own editor).
- [ ] **Step 2:** Run `npm run test:e2e -- show-when.spec.ts`. Fix product code only through a failing unit test first. For the known flake (site stops answering a `DELETE document-type` or a move): restart the site, remove `DTR E2E` leftovers through the API, run once more, and report it.
- [ ] **Step 3:** Run the whole E2E suite once. Record the real numbers for the report.
- [ ] **Step 4:** Commit: `test: conditional display in the browser, on pages and in blocks`.

### Task 10: Docs and the final check

**Files:**
- Modify: `README.md` (new section "Conditional display" after "Creation restrictions": what it does, the table of kinds, the evaluation rules in short, "tidy-screen, not access control", the limits of the spec's "Known limits"; remove its row from "Planned rules"; Our.Umbraco.ConditionalDisplayers under Credits as inspiration)
- Modify: `docs/extending.md` (`showWhen` stored shape and effective shape under "What you can rely on"; warnings sentence; `ConditionCheck`, the evaluator pair and the shared cases under "Add a rule inside this package"; the feature as the example next to `hide-probe.js`)
- Modify: `CLAUDE.md` (status paragraph; "Where things are": `Conditions` in Core and Infrastructure, `src/conditions`, `src/show-when`, `condition-cases.json`, `show-when.spec.ts`; "Things that bite": the server resolves the condition, a case goes into the table first, the cultures come from Umbraco's workspace contexts, anything else learned while building)
- Modify: `CONTRIBUTING.md` (Known limits: the spec's list, the dragged inline block included; the tests paragraph)
- Modify: `docs/superpowers/specs/2026-12-25-doctype-rules-overall-design.md` (the invariant trigger for a property that varies by language, as the spec says)
- Modify: `docs/superpowers/specs/2026-12-25-07-conditional-display-design.md` ("As built", for anything that turned out different)

- [ ] **Step 1:** Write the docs.
- [ ] **Step 2:** From a clean state run and record: `npm ci && npm test && npm run build` (client); in `src`: `dotnet build` (0 warnings), `dotnet test`, `dotnet pack -c Release --output ../artifacts/nuget`, `pwsh ../.github/scripts/check-package.ps1 -PackageDirectory ../artifacts/nuget`, `pwsh ../.github/scripts/tests/check-package.tests.ps1`; `pwsh scripts/check-pending-model-changes.ps1` (expected: no pending changes, the rules are JSON).
- [ ] **Step 3:** Commit: `docs: conditional display`.
- [ ] **Step 4:** Whole-branch review (superpowers:requesting-code-review) against the spec and this plan; fix what it finds, test first. Report the real results. Do not push.
