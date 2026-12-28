# Spec 7: Conditional display

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2 and
[spec 5a](2026-12-27-05a-property-rules-groundwork-design.md). Issue: #8.
Status: built; see [As built](#as-built).

## Intent

Some fields only make sense after another field has a certain value: a link picker when "Show button" is on, a text
box when another text box says "abc", a set of fields per choice in a dropdown. Today the editor sees all of them all
the time. This piece lets the person who builds the site say, on a property, "show only when" another property of the
same type has a certain value. The property appears and disappears while the editor types.

This spec also defines the condition and its evaluator. Spec 8 (conditional mandatory) uses the same ones on the
server.

## Goals

- Per property: "Show only when" with a trigger property, a comparison and a value.
- Works on pages, per language, and inside blocks.
- One evaluator, written twice (TypeScript and C#), proven equal by one shared table of cases.
- Stored with the document type's own Save button.

## Non-goals

- More than one condition per rule, "and"/"or", or conditions on something other than a property value (user, page,
  date). The stored shape is a list, so more can come later.
- A trigger on another page, on the parent block, or on the page from inside a block.
- Conditions on tabs and groups.
- Server enforcement: a hidden property keeps its value and can still be set through the API.

## Anti-goals

- A different answer in the browser and on the server for the same value.
- An editor who cannot publish because a field hidden by a condition fails validation.
- A property that can never be shown because two rules hide each other.

## Behaviour

- The property is shown when the condition holds, and hidden otherwise. A hidden property keeps its value; the value is
  saved unchanged and stays on the published page.
- The condition is evaluated when the page opens and on every change of the trigger, per language for a property that
  varies by language.
- Inside a block the trigger is another property of the same block part (content with content, settings with
  settings).
- The trigger's value counts, not whether the trigger is visible. A chain (A shows B, B shows C) works on values.
- A mandatory property cannot get the rule (spec 5a). A stored rule on a property that became mandatory is ignored
  with a warning. A property with a validation pattern can get it.
- When the trigger no longer exists, when its property editor no longer supports the stored comparison, or when the
  rules cannot be loaded, the property is shown.
- Together with spec 6: a property is shown only when no rule hides it.

### Conditions

| Trigger kind | Property editors | Comparisons | Value |
|---|---|---|---|
| Boolean | True/false | is on, is off | none |
| Text | Textbox, textarea, radio button list, email address | equals, does not equal, is empty, is not empty | text |
| Number | Integer, decimal | equals, does not equal, is empty, is not empty | number |
| List | Dropdown, checkbox list, tags | contains, does not contain, is empty, is not empty | one option |
| Other | every other editor | is empty, is not empty | none |

Stored comparisons: `equals`, `notEquals`, `contains`, `notContains`, `isEmpty`, `isNotEmpty`. "Is on" is stored as
`equals` with value `true`, "is off" as `equals` with value `false`.

The kind follows from the trigger's property editor schema alias; an editor not in the table is "Other".

### Evaluation **(my calls)**

The evaluator takes the trigger's kind, the raw value, the comparison and the stored value (a string). It accepts the
value as the browser holds it and as the server stores it.

- Boolean: `true`, `1`, `"1"`, `"true"` are on; everything else, empty included, is off.
- Text: empty is `null`, undefined or only white space. Comparison ignores case and surrounding white space, with
  invariant culture rules.
- Number: parsed with invariant culture, compared as numbers (`1.0` equals `1`). `0` is a value, not empty.
- List: an array, or a string holding a JSON array, or comma-separated text; blank entries are dropped. `contains`
  compares an option exactly, case included.
- Other: empty is `null`, undefined, white space, `[]`, `{}`, the strings `"[]"` and `"{}"`, a block value without
  blocks, a date value without a date.
- An empty value never equals or contains anything; it always satisfies `notEquals` and `notContains`.

## Approaches

1. **Evaluate in the browser, guard per property (chosen).** A feature watches the trigger values and puts deny rules
   on Umbraco's view guard through the applier of spec 5a. Supported API, instant, works per language and per block.
2. **Evaluate on the server and return visibility with the effective rules.** Cannot react while the editor types.
3. **Wrap or replace Umbraco's property element.** Full control, and breaks with every Umbraco release.

## Design

### Rules model

`PropertyRules.showWhen`: a list of `{ trigger, comparison, value? }`, where `trigger` is the key of a property type.
Exactly one item is accepted for now. Added to `IsEmpty`, the API model and the mapper. The condition type is shared
with spec 8: `RuleCondition` in `*.Core/Rules`, `ConditionComparison` as an enum with `[EnumMember]` names.

Validation on save (`DocTypeRulesService`), each with its own message:

- the trigger exists and belongs to the type that owns the property or to one of that type's compositions; it is not
  the property itself;
- the comparison is allowed for the trigger's kind, and a value is present exactly when the comparison needs one; a
  number value parses;
- variation: the trigger varies like the property, or the property varies by language and the trigger does not. An
  invariant property with a trigger that varies by language is refused (there is no single language to read), and so
  is a trigger that varies by segment (Umbraco's guard cannot target a segment). The overall design said "varies the
  same way"; the invariant trigger for a property that varies by language is added here, and the overall design is
  updated with it;
- no cycle: following `showWhen` triggers from the property never comes back to it, across the type and its
  compositions.

Clean-up (`ContentTypeSavedHandler`): a rule whose trigger property was removed is deleted, with a logged warning.
A rule is stored on the type that owns the controlled property, and its trigger can live on a composition of that
type. So when a property is removed from a type, the handler checks the rules of that type and of every type that
uses it as a composition.

Key references: the feature registers `showWhen[].trigger` with `RulesDraft` (spec 5a), so a rule that points at a
property that is not saved yet still points at it after the save.

Warnings, through an `IRuleWarningProvider` of spec 5a: rule ignored because the property is mandatory; comparison no
longer allowed for the trigger's kind (the data type changed); the trigger's variation no longer fits (it started to
vary after the rule was saved). In the last two cases the property is shown.

### Evaluator

- C#: `ConditionEvaluator` and `TriggerKinds` in `*.Core/Conditions`, no Umbraco dependency beyond the schema alias
  constants.
- TypeScript: `src/conditions/condition-evaluator.ts` and `trigger-kinds.ts`.
- One file of cases, `src/test/condition-cases.json`: kind, raw value (in browser shape and in stored shape),
  comparison, value, expected answer. A Vitest test and an NUnit test each run every case. A case is added there
  first for every evaluator change.

### Document type editor

Property Rules view: a box "Show only when", registered as `docTypeRulesPropertyEditor`, alias
`DocTypeRules.PropertyEditor.ShowWhen`.

- "Property": a dropdown of the other properties of the type and its compositions that are allowed as trigger for this
  property (variation rules above), by name with the alias. For a property of a composition edited on the composition,
  only the composition's own properties and those of its compositions.
- "Is": the comparisons of the trigger's kind.
- "Value": nothing, a text input, a number input, or a dropdown of the trigger's configured options (read from the
  trigger's data type; both `string[]` and `{ name, value }[]` are accepted). A stored option that no longer exists
  stays selected and is marked "(no longer an option)".
- A "Remove" action clears the rule.
- Disabled with the element and text of spec 5a when the property is mandatory, following the mandatory switch in
  the open settings without a save.

### Content editor

`ShowWhenFeature`, registered on `onApply` for the page and for each block part.

- Resolves each trigger key to its alias through the target's structure. An unresolved trigger: no decision.
- For a page, per language the workspace holds: reads the trigger's value for that language (or the invariant value
  for an invariant trigger), evaluates, and gives the applier `{ propertyKey, culture, view: false }` when the
  condition does not hold. For an invariant property: one decision without a culture.
- For a block part: one decision per property, on the part's own values.
- The first evaluation is synchronous, from the current values, so that a property that must be hidden is never
  rendered; after that it observes the values and evaluates on every change.
- Observes the element manager's values of a block, not the block list's: edits in a dialog reach the block list only
  on submit.

### Docs

README section "Conditional display" with the table of kinds, the evaluation rules in short and the limits.
`docs/extending.md`: the member, the condition shape, the warnings. `CLAUDE.md` and `CONTRIBUTING.md` as usual.
Our.Umbraco.ConditionalDisplayers under Inspiration.

### Known limits

- A new property with a default (a toggle that is on by default, a number with a minimum) on a page made before the
  property existed: the editor shows the default, the stored value is empty until the page is saved. The browser
  evaluates the default; spec 8's server check evaluates the empty value.
- A hidden property keeps its value. A site that must not show it on the website checks the trigger in its template.
- A hidden property is still validated: by its validation pattern and by its property editor's own rules (for
  example a maximum length). A hidden field with a value that breaks them stops publishing without a visible field.
- An inline block that was dragged does not follow its trigger until the editor leaves the Content tab and comes back:
  what was hidden stays hidden. Otherwise a property in a block follows every time (spec 5a, tested on Umbraco 17.9.0).
- Document blueprints: rules do not apply in the blueprint editor.
- Segments are not supported: a property or trigger that varies by segment cannot get or be used in a rule.
- Block limits of spec 5a: the first property of an inline block grid block, and rich text blocks outside their dialog;
  a block shows no properties until its structure has loaded, or for 10 seconds when a composition fails to load; when
  its structure or language changes, its fields are created again and lose the focus.
- Third-party property editors are "Other" (empty / not empty) unless their schema alias is one of Umbraco's.

### From building spec 5a

- This piece needs an `IEffectiveRulesContributor`: a typed `showWhen` does not reach the effective rules by itself. Add
  it to `EffectivePropertyRules`, its API model and the mapper; the contributor copies it.
- Register the feature's contexts for the page and the block with the class itself, not with an import: a feature that
  registers after the rules arrived makes its properties flash.
- On a page, `onApply` can run before the values are there. The first evaluation then sees no value; observe the
  trigger with `target.observeValue`, which also gives the first one.
- A condition whose trigger was removed and added again in one save follows it by alias. After a save the draft forgets
  a deleted property, so the condition does not move to an unrelated property that takes the alias later.

## Done when

- A link picker appears when a toggle is switched on and disappears when it is switched off, without a save.
- A textbox appears when another textbox says "abc" (also " ABC "), and a property follows a dropdown.
- In a split view of two languages, each side follows its own trigger value.
- The same inside a block, in the dialog and inline in a block list.
- A page opened with the trigger off never renders the property.
- A cycle is refused on save with a message that names the properties.
- Both evaluators pass every case of the shared table.

## Tests

- Vitest: evaluator against the table, trigger kinds, the feature with a fake target (first decision synchronous,
  change, language, unresolved trigger), the control's state (comparisons per kind, value input per kind, options).
- NUnit: evaluator against the table, validation (each refusal, cycle across a composition), clean-up, warnings.
- Integration: save and read through the API, clean-up when the trigger is deleted, effective rules of a composition.
- Browser: toggle, textbox and dropdown triggers; a language-variant page in split view; a block (dialog and inline);
  value kept after hide, save and reload; the cycle message; a trigger switched on and off five times in a block; a
  rule made on a new, unsaved property with a new, unsaved trigger, saved in one go.

## Left to the builder

- The exact validation messages.
- How options of a dropdown trigger are loaded in the Rules view.
- The layout of the box.

## Inspiration

Our.Umbraco.ConditionalDisplayers. No code is copied.

## Corrections from planning

Found while planning; where they differ from the text above, these count.

1. **The server resolves the condition, not the browser.** The spec lets the feature resolve the trigger key to an alias through the target's structure. The structure cannot give the trigger's *kind* (that needs the data type, which is loaded asynchronously), and compositions can arrive after the rules, so a hidden property could flash. Instead the contributor writes resolved conditions into the effective rules: `showWhen: [{ triggerAlias, kind, comparison, value?, variesByCulture?, triggerVariesByCulture? }]`. The first evaluation then needs nothing but the values.
2. **"The property is shown" is decided on the server.** A condition is left out of the effective rules when the property is mandatory, the trigger is gone, the comparison no longer fits the trigger's kind or the variation no longer fits. The browser shows a property without a condition. The warnings come from the same check.
3. **The feature needs the languages.** The groundwork's target does not say which languages a page has or which language a block is on. The feature's two contexts read that from Umbraco's own workspace contexts (`languages` of the document workspace, `variantId` of the block workspace). The target is not changed.
4. **Boolean is the exception to "an empty value never equals anything":** an empty toggle is off, so "is off" holds for it.
5. **A cycle through a composition cannot be saved** (a composition's rule cannot point at a property of the type that uses it), but it can exist after compositions are rearranged. The check still walks the type and its compositions.

## As built

Where the text above differs, this section and the code are right. The five corrections from planning are built as
written there: the server resolves the condition, the server decides when the property is shown anyway, the feature's
contexts read the languages from Umbraco, an empty toggle is off, and the check for cycles walks the compositions.
Also different, or not said above:

1. **An incomplete edit keeps the old rule.** The box writes a condition only when it is complete. Until then the rule
   that was stored stays, also after Submit, and the box says so under its rows; without a stored rule it says that
   nothing is set yet. The hint can show for a moment while the data type of a newly chosen trigger loads.
2. **`ConditionCheck.Message` has a fifth parameter,** the condition: some messages name its comparison or its value.
3. **A condition keeps no unknown members,** unlike the sections of the rules. `null` entries in the list are dropped
   and an empty list is stored as no rule.
4. **`isEmpty` and `isNotEmpty` refuse any `value`,** an empty string included.
5. **Text is compared as .NET's `OrdinalIgnoreCase` does,** one character for one character, not with the rules of the
   invariant culture. The TypeScript evaluator follows that. The differences that are left are in CONTRIBUTING.md.
6. **The value input of the box writes on `change`,** when the field is left. In the content editor, Umbraco's number
   editor does the same, so a property that depends on a number follows then and not per key. A text trigger is
   followed per key.
7. **A changed list trigger** keeps the value only when it is among the options of the new trigger, or when that has
   no fixed options.
8. **The clean-up reads all document types** on each save of a document type, to find those that use it.
9. **The C# evaluator is not called by the product yet.** It is there for spec 8 and is held equal by the shared table.
10. **A rule that no longer fits blocks later saves.** After the trigger's property editor or a variation changed, the
    stored rule is ignored with a warning, and the rules of that document type cannot be saved again until it is
    changed or removed: the save is refused with the reason. A rule on a property that became mandatory is the
    exception. When the comparison or the value no longer fits, the box shows the stored comparison and says so.
11. **The editor drops the rule of a deleted trigger too.** After the save of the document type, the open draft removes
    it as the server does, so a later save of other rules does not send it again.

Not tested in a browser: the settings part of a block, a trigger on a composition, and a page whose rule is ignored
because the property became mandatory. Unit and integration tests cover them.
