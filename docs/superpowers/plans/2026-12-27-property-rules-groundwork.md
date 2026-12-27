# Property Rules Groundwork Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give specs 6, 7 and 8 one shared base for acting on properties of pages and blocks, without shipping a rule or changing anything an editor sees.

**Architecture:** On the server the effective rules get their own classes, include the containers of compositions and `canHide`, and pass through DI-registered contributors; warning providers fill the existing warnings. In the client one `EffectiveRulesTarget` describes a page or a block part, one `PropertyRuleApplier` per target owns Umbraco's property guards, and the same `CurrentDocumentRules` class drives the page and each part of a block. The document type editor gets warnings, a "not available" element, key references in `RulesDraft` and controls for element types.

**Tech Stack:** .NET 10, Umbraco 17, NUnit + Moq, Lit + Vitest, Playwright.

**Spec:** `docs/superpowers/specs/2026-12-27-05a-property-rules-groundwork-design.md` (issue #25)

## Global Constraints

- Read `CLAUDE.md` first ("Rules" and "Things that bite"). StyleCop, licence header on every C# file, 0 warnings, classes and interfaces `internal`, classes `sealed`.
- Tests first: every test is seen failing before the code that makes it pass.
- This piece ships no rule member, no rule control, no contributor and no warning provider, and changes nothing an editor sees. Test-only code lives in the test projects and in `test-sites/Website-V17/App_Plugins/DocTypeRulesE2E`.
- Umbraco facts come from `C:\forks\Umbraco-CMS-release-17.4.2\Umbraco-CMS-release-17.4.2\src`. A client API you use must also exist in `node_modules/@umbraco-cms/backoffice` (17.0.2). Search nothing else in `node_modules`.
- Client logic lives in plain classes and functions that Vitest can load; contexts and elements only connect them. Most `@umbraco-cms/backoffice` modules do not load in Vitest (`observable-api` does): mock them, or use `import type`.
- `EffectiveRulesContext` (C# record, Task 2) is something else than the client context `DocTypeRules.EffectiveRulesContext`. The client context gets no new public members.
- Only `PropertyRuleApplier` touches `propertyViewGuard` and `propertyWriteGuard`. It never adds a rule with `permitted: true`. (The probe of Task 1 is the only exception, and test-only.)
- Uniques, exactly: `DocTypeRules.<feature>.<propertyKey>`, with `.<culture>` when the decision has a culture; the loading rule is `DocTypeRules.Loading`. The wait limit is 3000 ms.
- Client text, exactly: `Not available for a mandatory property.`
- A new manifest alias starts with `DocTypeRules.`. A new localization key is added to `src/localization/en.ts` and to the ordered list in `src/entry.test.ts`.
- Never reset, replace or delete the test site's database (`test-sites/Website-V17/umbraco/Data`). E2E tests create `DTR E2E …` items and remove them.
- Restart the test site after a client rebuild and after a change in `App_Plugins/DocTypeRulesE2E`. Stop the test site you started before a full `dotnet build`; stop only processes you started.
- Do not commit `.claude/`: `git add -A -- . ':!.claude'`.

Path shorthands: `Core/`, `Infrastructure/`, `BackOffice/` are `src/code/Umbraco.Community.DocTypeRules.<name>/`; `Client/` is `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/src/`; `Infrastructure.Tests/`, `BackOffice.Tests/`, `Integration.Tests/`, `E2E/` are `src/test/Umbraco.Community.DocTypeRules.<name>/`; `Marker/` is `test-sites/Website-V17/App_Plugins/DocTypeRulesE2E/`.

## Review Focus

1. Opening another page while the rules of the first are still loading: no deny rule of the first page stays, the loading rule does not stay, and the late answer is not applied. Tests in Tasks 5 and 10.
2. A request that takes longer than 3 seconds shows all properties, does not blank them again, and its late rules are still applied. Tests in Tasks 4, 5 and 10.
3. A stored unknown member named `canHide`, `hidden` or `readOnly` (any casing) cannot reach the effective rules or duplicate a JSON member. Test in Task 2.
4. A warning provider that throws does not turn a save that succeeded into an error. Test in Task 3.
5. A rule that points at an unsaved property which has no rules itself still points at it after the save; `RulesDraft` knows aliases of edited properties only today. Test in Task 9.

---

### Task 1: Does a property in a block follow a guard? (gate)

**Outcome (2026-12-27): the defect is real; the product owner chose the workaround of the spec's section "Hiding inside blocks: an Umbraco defect and its workaround". The two tests of this task pass and are committed as they are; Task 6 builds the workaround and adds the situations that fail without it. The text below is kept as the record of the gate.** This answered the spec's risk section. Tasks 2 to 11 did not start until it was answered. Reading Umbraco's `src/packages/block/block/workspace/views/edit/block-workspace-view-edit-properties.element.ts` (`#processPropertyStructure`) suggests the test can fail: each pass adds the property's key to the visible list again, a deny removes one entry. That is a finding for the product owner, not something to work around.

**Files:**
- Create: `Marker/block-guard-probe.js`, `E2E/tests/block-guard.spec.ts`
- Modify: `Marker/umbraco-package.json`, `E2E/tests/helpers.ts`, `E2E/tests/leftovers.teardown.ts`

**Interfaces — Produces** (in `helpers.ts`, used again in Task 10; existing callers that pass strings keep working):
```ts
type PropertyDefinition = string | { alias: string; dataType?: string; mandatory?: boolean };
type PropertyValue = { alias: string; value: unknown };
type BlockDefinition = { contentType: string; values: PropertyValue[] };
// Backend.createDocumentType options: properties?: PropertyDefinition[]; isElement?: boolean  (next to the present ones)
// Backend.createPage: accepts values?: PropertyValue[] (culture and segment null)
// Backend.createBlockListDataType(purpose: string, elementType: string, options?: { inline?: boolean }): Promise<string>  // the key
export function blockListValue(blocks: BlockDefinition[]): unknown;
```
`createBlockListDataType` posts to `/umbraco/management/api/v1/data-type`: `{ id, name: 'DTR E2E …', editorAlias: 'Umbraco.BlockList', editorUiAlias: 'Umb.PropertyEditorUi.BlockList', parent: null, values: [{ alias: 'blocks', value: [{ contentElementTypeKey }] }, { alias: 'useInlineEditingAsDefault', value: inline }] }`. `blockListValue` returns `{ layout: { 'Umbraco.BlockList': [{ contentKey }] }, contentData: [{ key, contentTypeKey, values: [{ alias, culture: null, segment: null, value }] }], settingsData: [], expose: [{ contentKey, culture: null, segment: null }] }`. `cleanUp` removes pages, then document types that use a data type, then data types, then element types; the leftover check also looks for `DTR E2E` data types.

- [ ] **Step 1: The probe.** A `workspaceContext`, alias `DocTypeRules.E2E.BlockGuardProbe`, condition `Umb.Condition.WorkspaceAlias` matching `Umb.Workspace.Block`, in its own file because `marker.js` already exports an `api`. It consumes `UMB_BLOCK_WORKSPACE_CONTEXT` from `@umbraco-cms/backoffice/block` and listens on `document` for the event `dtr-e2e-block-guard` with detail `{ alias, denied }`. It finds the property's `unique` by alias in `workspace.content.structure.getContentTypes()` and adds `{ unique: 'DocTypeRules.E2E.BlockGuard', permitted: false, propertyType: { unique } }` to `workspace.content.propertyViewGuard`, or removes that unique. It then writes `denied` or `permitted`, read back from `propertyViewGuard.getRules()`, to an `<output data-mark="dtr-e2e-block-guard" hidden>` in `document.body`. `destroy` removes the listener and the output.
- [ ] **Step 2: The helpers** above.
- [ ] **Step 3: The test.** Setup: element type `block` with `title` and `teaser`, composed with a second element type that has `extra` (a composition gives the structure more than one emission); a block list data type; a document type with one property of it; a page with one block. Two tests:
  - `a property in a block dialog follows a guard rule every time` (`inline: false`; click the block entry, the dialog is `umb-workspace-modal`)
  - `a property in an inline block follows a guard rule every time` (`inline: true`; expand with `button#open-part` in `umb-inline-list-block`)

  Each waits until `title`, `teaser` and `extra` are visible (`umb-block-workspace-view-edit-property`, filtered on the label) and then 2 seconds more, so that the structure has settled. Then five times: dispatch `denied: true`, expect the output `denied`, expect `title` to have count 0 and `teaser` to be visible; dispatch `denied: false`, expect the output `permitted`, expect `title` to have count exactly 1. Use `expect.soft` for the property assertions with the round number in the message, so that one run shows every round. The locators come from the source: when one does not match, correct the locator, never the assertion.
- [ ] **Step 4: Run it.** Start the test site, then in `E2E`: `npx playwright test block-guard --repeat-each=3`. First prove that the test can fail: with the `addRule` line of the probe commented out, the first round must fail. Restore the line, restart the site and run again.
- [ ] **Step 5: Decide.**
  - **Every round of every run passed:** run the whole suite (`npm run test:e2e`), stop the site and commit `test: a property in a block follows a guard rule`.
  - **Any round failed while the output shows the right guard state: STOP.** Do not commit, do not change the test, do not build a workaround. Report **BLOCKED** with: which variant (dialog, inline) and which rounds failed, whether the property stayed visible, stayed hidden or appeared twice, the output's value at that moment, the Umbraco version of the test site and the path of the Playwright trace. The plan does not continue: the product owner decides whether blocks ship with this limit, wait for a workaround or are held back.

### Task 2: Own classes for the effective rules, `canHide` and contributors

**Files:**
- Create in `Core/Rules/`: `EffectivePropertyRules.cs`, `EffectiveContainerRules.cs`, `EffectiveRulesContext.cs`, `IEffectiveRulesContributor.cs`, `HideEligibility.cs`
- Create in `BackOffice/Models/`: `EffectivePropertyRulesModel.cs`, `EffectiveContainerRulesModel.cs`
- Modify: `Core/Rules/EffectiveRules.cs`, `Infrastructure/Rules/DocTypeRulesService.cs`, `BackOffice/Models/EffectiveRulesModel.cs`, `BackOffice/Models/RuleModelMapper.cs`, `BackOffice/Configuration/ConfigureSwaggerOptions.cs`
- Test: create `Infrastructure.Tests/Rules/HideEligibilityTests.cs`; modify `Infrastructure.Tests/Rules/DocTypeRulesServiceTests.cs`, `BackOffice.Tests/RuleModelMapperTests.cs`, `Integration.Tests/ManagementApi/EffectiveRulesApiTests.cs`, `RulesApiTests.cs`; adapt `Integration.Tests/Rules/ContentTypeNotificationTests.cs` if it no longer compiles
- Regenerate: `Client/api`

**Interfaces — Produces** (specs 6 and 8 build on these):
```csharp
internal sealed class EffectivePropertyRules { public bool? CanHide { get; set; } public Dictionary<string, JsonElement>? Extra { get; set; } }
internal sealed class EffectiveContainerRules { public Dictionary<string, JsonElement>? Extra { get; set; } }   // Extra: [JsonExtensionData]
internal sealed record EffectiveRules(
    Guid DocumentTypeKey, DocumentRules Document,
    Dictionary<Guid, EffectivePropertyRules> Properties, Dictionary<Guid, EffectiveContainerRules> Containers);

internal interface IEffectiveRulesContributor { void Apply(EffectiveRules effective, EffectiveRulesContext context); }
// Properties and Containers: the merged *stored* sections, own type and compositions. Read-only for a contributor.
internal sealed record EffectiveRulesContext(
    IContentType ContentType, IReadOnlyCollection<string> UserGroupAliases,
    IReadOnlyDictionary<Guid, PropertyRules> Properties, IReadOnlyDictionary<Guid, ContainerRules> Containers);

internal static class HideEligibility
{
    public static bool CanHide(IPropertyType propertyType);
    public static bool CanHide(PropertyGroup container, IContentTypeBase owner);   // the owner's own groups and properties
}
```
`DocTypeRulesService(IContentTypeService, IDocTypeRulesStore, IEnumerable<IEffectiveRulesContributor>)`. JSON: `canHide` only ever `false`, otherwise absent.

The stored sections are in the context because the effective classes do not carry what a feature stores: when spec 6 types its group lists on `PropertyRules`, they are no longer in `Extra`, and its contributor reads them from the context. A contributor adds an entry to `effective` when the property has none.

- [ ] **Step 1: Failing tests.**
  - `HideEligibilityTests`, one table for a property: neither mandatory nor pattern → yes; pattern only → yes; mandatory → no; mandatory with pattern → no. For a container: empty group → yes; group with a mandatory property → no; tab with one directly → no; tab whose group (alias `tab/group`) holds one → no; mandatory property in another group → yes.
  - `DocTypeRulesServiceTests`: change `Effective_rules_merge_the_property_rules_of_all_compositions` and `Effective_rules_of_a_type_without_rules_include_those_of_its_compositions` to expect the containers of all compositions. Add `Own_rules_win_over_those_of_a_composition_for_the_same_key` (properties and containers), `A_mandatory_property_has_CanHide_false` (own, from a composition, with and without stored rules), `Another_property_has_no_CanHide` and no entry when it has no rules, `Unknown_members_pass_through`, `Effective_only_members_are_not_taken_from_stored_rules` (`canHide`, `Hidden`, `READONLY` in `Extra` of a property and a container), `Effective_only_members_are_dropped_on_save`, `Contributors_run_in_registration_order`, `A_contributor_gets_the_group_aliases_the_type_and_the_stored_sections`, `Changing_effective_rules_does_not_change_the_stored_rules` (a contributor adds and removes `Extra` members; a second call gives the original again).
  - `RuleModelMapperTests`: `CanHide_and_unknown_members_map_to_the_effective_model`.
  - `EffectiveRulesApiTests`: `Composition_ReturnsItsContainerRules`, `MandatoryProperty_HasCanHideFalse`, `OtherProperty_HasNoCanHideMember`. `RulesApiTests`: `Get_ReturnsNoCanHide` for a type with a mandatory property; `The_sections_are_optional_in_the_openapi_document` (`canHide` is not in `required`).
- [ ] **Step 2:** `dotnet test` in `src`; expected: the new tests fail (compile errors first).
- [ ] **Step 3:** Implement. `Merge` copies each stored section into a new effective one (with a new `Extra` dictionary: the stored objects are cached), leaves out the effective-only names ignoring case, adds `CanHide = false` for every property of `CompositionPropertyTypes` that cannot be hidden, and then runs the contributors. A contributor's exception is not caught: the request fails and the client shows every property. `Normalize` drops the effective-only names from property and container sections; keep their names in one place in `Core/Rules`. `OptionalRulesDocumentFilter` handles a list of section model types instead of `DocumentRulesModel` alone: `DocumentRulesModel`, `PropertyRulesModel`, `ContainerRulesModel`, `EffectivePropertyRulesModel`, `EffectiveContainerRulesModel`.
- [ ] **Step 4:** `dotnet build` (0 warnings) and `dotnet test`; expected: all pass.
- [ ] **Step 5:** Start the test site, `npm run generate-client` in the client folder (see CLAUDE.md, Commands), stop the site. `types.gen.ts` has `canHide?` on the effective property model only. `npm test` and `npm run build` pass; `Client/rules/types.ts` keeps exporting `EffectiveRules` from the generated models.
- [ ] **Step 6:** Commit `feat: effective rules have their own classes, composition containers and canHide`.

### Task 3: Rule warnings on the server

**Files:**
- Create: `Core/Rules/IRuleWarningProvider.cs`
- Modify: `Core/Rules/RuleWarning.cs`, `Infrastructure/Rules/DocTypeRulesService.cs`, `BackOffice/Models/RuleWarningModel.cs`, `BackOffice/Models/RuleModelMapper.cs`
- Test: `Infrastructure.Tests/Rules/DocTypeRulesServiceTests.cs`, `BackOffice.Tests/RuleModelMapperTests.cs`, `Integration.Tests/ManagementApi/RulesApiTests.cs` (or a new fixture on `RulesApiTestBase<T>` whose `CustomTestSetup` registers the test provider)
- Regenerate: `Client/api`

**Interfaces — Produces:**
```csharp
internal sealed record RuleWarning(string Code, string Message, Guid? PropertyKey = null, Guid? ContainerKey = null);
internal interface IRuleWarningProvider { IEnumerable<RuleWarning> GetWarnings(DocTypeRuleSet rules, IContentType contentType); }
```
`DocTypeRulesService(IContentTypeService, IDocTypeRulesStore, IEnumerable<IEffectiveRulesContributor>, IEnumerable<IRuleWarningProvider>, ILogger<DocTypeRulesService>)`. API model: `RuleWarningModel` gets `containerKey`, declared the way `propertyKey` is.

- [ ] **Step 1: Failing tests.** Service: `Get_returns_the_warnings_of_all_providers` (in registration order), `Save_returns_the_warnings_for_the_saved_rules`, `A_rejected_save_asks_no_provider`, `A_failing_provider_is_logged_and_the_others_still_count` (for get and save, also when the exception comes while enumerating). Mapper: `Container_key_maps`. API with a provider that warns for a property and a container: `Get_ReturnsWarnings`, `Put_ReturnsWarnings`; without one the present tests still see an empty list.
- [ ] **Step 2:** `dotnet test`; expected: the new tests fail.
- [ ] **Step 3:** Implement. Materialize each provider's result inside its own `try`: at a `PUT` the rules are stored already, so a failing provider must not make the request fail.
- [ ] **Step 4:** `dotnet build` (0 warnings), `dotnet test`; expected: all pass. Regenerate the client as in Task 2, Step 5; `npm test` passes.
- [ ] **Step 5:** Commit `feat: warning providers for rules`.

### Task 4: The target and the applier

**Files:**
- Create in `Client/effective/`: `effective-rules-target.ts`, `property-rule-applier.ts`
- Test: `effective-rules-target.test.ts`, `property-rule-applier.test.ts` (mock `@umbraco-cms/backoffice/variant` with a small `UmbVariantId`)

**Interfaces — Consumes:** `EffectiveRules` of `Client/rules/types.ts` with `properties[key].canHide?: boolean` (Task 2).

**Produces:**
```ts
export type RulesTargetPart = 'document' | 'content' | 'settings';
/** What UmbDocumentWorkspaceContext and UmbBlockElementManager have in common, plus their validation context. */
export interface RulesTargetSource {
  readonly propertyViewGuard: UmbVariantPropertyGuardManager;
  readonly propertyWriteGuard: UmbVariantPropertyGuardManager;
  readonly structure: UmbContentTypeStructureManager;
  readonly values: Observable<Array<{ alias: string; culture?: string | null; segment?: string | null; value?: unknown }> | undefined>;
  getValues(): …;                       // the same, now
}
export class EffectiveRulesTarget {
  constructor(part: RulesTargetPart, source: RulesTargetSource, getValidation: () => UmbValidationContext | undefined);
  readonly part; readonly propertyViewGuard; readonly propertyWriteGuard; readonly structure;
  get validation(): UmbValidationContext | undefined;   // undefined until Umbraco provided it
  readonly applier: PropertyRuleApplier;
  getValue(alias: string, culture?: string | null): unknown;                  // synchronous; no culture = invariant
  observeValue(alias: string, culture?: string | null): Observable<unknown>;  // emits at once, then on change
}

export const RULES_WAIT_LIMIT_MS = 3000;
export type PropertyRuleDecision = { propertyKey: string; culture?: string; view?: false; write?: false };
export class PropertyRuleApplier {
  set(feature: string, decisions: PropertyRuleDecision[]): void;   // for features: replaces all decisions of the feature
  // For the contexts only:
  useRules(rules: EffectiveRules | undefined): void;               // source of canHide
  hold(): void; release(): void; destroy(): void;
}
```
**`removeContainers(feature: string, containerKeys: string[]): void` is reserved, not shipped.** Spec 6 adds it to this class with this signature; the class comment says that container removal belongs here. The groundwork contains no stub.

- [ ] **Step 1: Failing tests.**
  - Applier, with fake guards that keep a rule list like Umbraco's (`addRule` replaces the same unique; `removeRules`, `getRules`, `clearRules`): `adds a deny rule per decision` (exact unique, `propertyType.unique`, `variantId` with a culture only when given), `uses the view guard for view and the write guard for write`, `removes the rules that are no longer in the list`, `leaves rules of other features and of Umbraco alone`, `never adds permitted true`, `adds again what Umbraco cleared` (after `clearRules`, the same `set` adds the rules), `does not touch rules that are already there`, `skips a view decision for a property that cannot be hidden, and keeps its write decision`, `rejects a feature name with a dot or the name Loading` (throws).
  - Messages, with a fake `messages`: `removes client messages of a property that becomes hidden` (its own path and paths below it, for example of a nested block), `removes only the messages of the decision's culture`, `leaves server messages, other properties and an alias that starts the same`, `removes nothing for a property that was hidden already`, `works without a validation context`.
  - Loading, with fake timers: `hold denies every property` (one view rule `DocTypeRules.Loading` without `propertyType`), `release removes it`, `it goes after 3 seconds`, `hold after the limit does nothing until release`, `hold twice does not extend the wait`, `set works while holding and after the limit`, `destroy removes the loading rule and stops the timer`.
  - Target: `getValue finds the invariant value`, `getValue finds the value of a culture`, `ignores values with a segment`, `observeValue emits now and only when the value changes`, `gives undefined before the data is there`, `validation follows the getter`.
- [ ] **Step 2:** `npm test`; expected: they fail.
- [ ] **Step 3:** Implement. `set` compares with `guard.getRules()`, not with a memory of its own, because Umbraco clears the guards in `resetState`. The alias of a property comes from `structure.getContentTypes()`. Umbraco's message path is `$.values[?(@.alias == 'x' && @.culture == 'en-US' && @.segment == null)].value` with `null` for invariant (`UmbDataPathPropertyValueQuery`), on a page as in a block part. Take the paths from `messages.getNotFilteredMessages()` and remove each with `removeMessagesByTypeAndPath('client', path)`.
- [ ] **Step 4:** `npm test` and `npm run build`; expected: pass.
- [ ] **Step 5:** Commit `feat: one class that puts rules on the property guards`.

### Task 5: The page: target in `onApply`, early start, wait then show

**Files:**
- Modify in `Client/effective/`: `current-document-rules.ts`, `effective-rules.context.ts`
- Test: `current-document-rules.test.ts`, `effective-rules.context.test.ts` (its `FakeWorkspace` gets guards, `values` and `structure.ownerContentType`)

**Interfaces — Consumes:** `EffectiveRulesTarget`, `PropertyRuleApplier` (Task 4). **Produces:**
```ts
export type ApplyEffectiveRules = (rules: EffectiveRules | undefined, target: EffectiveRulesTarget) => void;
/** What CurrentDocumentRules needs of a loader; EffectiveRulesLoader has it. */
export interface EffectiveRulesSource {
  get(unique: string): EffectiveRules | undefined; load(uniques: string[]): Promise<void>; reset(): void;
}
// CurrentDocumentRules: constructor(source: EffectiveRulesSource, publish, warn); new method:
//   useTarget(target: EffectiveRulesTarget | undefined): void
```
`rules` stays the first argument: `onApply(callback)` with one argument is public contract. `target` is internal. The callback is still called with `undefined` when the document changes; a feature then calls `target.applier.set(feature, [])`. Specs 6, 7 and 8 register like this for the page, and the same way for blocks (Task 6).

- [ ] **Step 1: Failing tests.**
  - `CurrentDocumentRules`: `gives the callback the rules and the target`, `runs no callback without a target`, `runs the callbacks when the target arrives after the rules`, `holds while the rules load`, `releases after the callbacks ran` (order: `useRules`, publish, callbacks, `release`; so a hidden property never flashes), `does not hold when the rules are known`, `releases when loading fails, without running a callback`, `releases when there is no document type`, `applies rules that arrive after the limit`, `opening another document while loading drops the first answer and holds for the second`, `a throwing callback still releases`, `destroy destroys the applier`. The present tests keep passing with a fake target.
  - Context: `starts loading when the owner content type is known, before the data`, `does not use data of the previous document`, `the data's type replaces the owner type`, `starts over when the workspace resets` (unique, data and structure cleared), `requests a type once when both give the same`, `gives the page's validation context to the target`.
- [ ] **Step 2:** `npm test`; expected: the new tests fail.
- [ ] **Step 3:** Implement. The context merges `workspace.unique`, `workspace.data` and `workspace.structure.ownerContentType`. With data, the type is used only when `data.unique === unique` (as now) and the owner type is not looked at. Without data, the type is the owner type's `unique`: Umbraco clears data and structure in `resetState`, so the owner type then belongs to what is being opened. It cannot be tied to a document more closely than that; data that arrives corrects it. The validation context comes from `UMB_VALIDATION_CONTEXT` (`@umbraco-cms/backoffice/validation`), in a second `consumeContext`. When the workspace goes, call `show(undefined)` before `useTarget(undefined)`, so that the callbacks can clean up.
- [ ] **Step 4:** `npm test`, `npm run build`; restart the test site and run `npm run test:e2e`; expected: all pass, the present display and probe tests included.
- [ ] **Step 5:** Commit `feat: effective rules start earlier and properties wait for them`.

### Task 6: The block rules context

**Files:**
- Create in `Client/effective/`: `content-type-rules-source.ts`, `block-rules.context.ts`, `block-rules.context-token.ts`, `block-property-list-hold.ts`
- Modify: `E2E/tests/block-guard.spec.ts`, `E2E/tests/helpers.ts`
- Modify: `Client/effective/manifests.ts`
- Test: `content-type-rules-source.test.ts`, `block-rules.context.test.ts` (mocks as in `effective-rules.context.test.ts`)

**Interfaces — Consumes:** `CurrentDocumentRules`, `EffectiveRulesSource`, `ApplyEffectiveRules` (Task 5), `forContentType(unique): Promise<EffectiveRules | undefined>` of the effective rules context. **Produces:**
```ts
export const UMB_DOCTYPE_BLOCK_RULES_CONTEXT = new UmbContextToken<DocTypeRulesBlockRulesContext>('DocTypeRules.BlockRulesContext');
export class DocTypeRulesBlockRulesContext extends UmbContextBase {
  /** Runs for the content part and the settings part, each with its own rules and target. Returns what unregisters it. */
  onApply(callback: ApplyEffectiveRules): () => void;
}
/** Lets CurrentDocumentRules load through the page's context, which owns the cache. */
export class ContentTypeRulesSource implements EffectiveRulesSource {
  constructor(forContentType: (unique: string) => Promise<EffectiveRules | undefined>);
}
```
Manifest: `workspaceContext`, alias `DocTypeRules.WorkspaceContext.BlockRules`, condition `Umb.Condition.WorkspaceAlias` matching `Umb.Workspace.Block`, with `api: DocTypeRulesBlockRulesContext` (the class, imported statically by the manifest file, so that it is in the entry bundle; never `() => import(…)`: a lazy context arrives after Umbraco's list has run). The context is internal: not exported from `entry.ts`.

**The workaround for Umbraco's block property list** (spec section "Hiding inside blocks: an Umbraco defect and its workaround"; read it, and the measured experiment in `.superpowers/sdd/2026-12-27-property-rules-groundwork/task-1-report.md` under "Workaround experiment" with its throwaway code in `task-1-evidence/workaround/` as a starting point, not as code to copy). A plain class, one instance per part, created by the context in the same callback in which it gets the block workspace, before anything asynchronous:
```ts
/** Keeps Umbraco's block property list at one copy per property. */
export class BlockPropertyListHold {
  static readonly unique = 'DocTypeRules.BlockStructure';
  constructor(part: { propertyViewGuard: GuardLike; structure: StructureLike }, defer?: (run: () => void) => void); // defer: setTimeout 0 by default
  start(): void;    // adds the rule now; removes it one deferred task after structure.whenLoaded() settles (resolve or reject); afterwards a change of structure.contentTypes starts a repair
  destroy(): void;  // removes the rule and stops observing
}
```
The rule is `{ unique, permitted: false }` without `propertyType`. A repair: add the rule, for every property of `structure.getContentTypeProperties()` (or the 17.0.2 equivalent) call `structure.updateProperty` to change its `description` and once more to restore it, then remove the rule one deferred task later. A hold and a repair last at most `BLOCK_STRUCTURE_WAIT_LIMIT_MS = 10000` (exported), because `whenLoaded()` never settles when a composition fails to load; after the limit the rule goes and the watch starts, so that a structure that still arrives is repaired. A change of the part's `variantId` starts a repair too. It is independent of `DocTypeRules.Loading` and of the 3000 ms. `GuardLike` and `StructureLike` are local structural types, so that Vitest loads the class.

- [ ] **Step 1: Failing tests.** Context: `gives the callback the rules of the content element type and of the settings element type` (parts `content` and `settings`, each with the guards, structure and `validation` of its own manager), `a block without settings only calls back for the content with rules`, `drops an answer that arrives after the element type changed`, `drops an answer after destroy`, `holds each part until its own rules arrive`, `does nothing without an effective rules context above it` (no request, no guard rule), `a callback registered later runs at once for the parts that have rules`, `unregistering stops both parts`, `the structure hold of both parts is in place before the first await`. Hold (`block-property-list-hold.test.ts`): `adds the rule at start`, `removes it one task after the structure has loaded`, `removes it when loading the structure fails`, `keeps it while the structure loads, however long`, `a later change of the content types holds, touches every property twice and releases`, `the descriptions are unchanged after a repair`, `destroy removes the rule and a later structure change does nothing`. Source: `keeps a loaded answer`, `asks again after a failed one`. Manifest test: alias, type and condition.
- [ ] **Step 2:** `npm test`; expected: they fail.
- [ ] **Step 3:** Implement. Consume `UMB_BLOCK_WORKSPACE_CONTEXT` (`@umbraco-cms/backoffice/block`) and `UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT`. Create one `CurrentDocumentRules` per part when both are there, with `show` on the manager's `contentTypeId` and a target made from the manager with `() => manager.validation`. Follow CLAUDE.md for `destroy` (`super.destroy()` before states).
- [ ] **Step 4:** `npm test`, `npm run build`; expected: pass.
- [ ] **Step 4a: Browser proof.** Extend `E2E/tests/block-guard.spec.ts` (it uses the raw probe of Task 1, which adds the rule directly on Umbraco's guard; the package's context now does the holding) with: `a property in an inline block that was just added follows a guard rule every time`, `… in an inline block with a late composition …`, `… in a block dialog with a late composition …` (delay the element type's composition request by 3 seconds with `page.route`; find the request in the throwaway spec), `a property of the settings part follows`, `a property of a block grid block in a dialog follows` (helper `createBlockGridDataType` next to the block list one), and for each of the three first ones a variant with the rule present before the block opens (the property is never attached, then appears once when permitted). Wait with `expect(locator).toHaveCount`/`toBeVisible`, never `locator.all()`. First run them against the build **without** the hold (stash the hold's `start()` call): the three first must fail in every round, as in Task 1's evidence. Then with it: `npx playwright test block-guard --repeat-each=3`, every round of every run passes, no property is ever rendered twice. If a situation still fails with the hold: STOP and report BLOCKED with the trace.
- [ ] **Step 5:** `npm run test:e2e`, stop the site, commit `feat: effective rules for blocks`.

### Task 7: Warnings, "not available" and the live mandatory state

**Files:**
- Create in `Client/rules/`: `can-hide.ts`, `property-mandatory.ts`, `rule-warnings.ts`, `views/not-available.element.ts`, `views/render-warnings.ts`
- Modify: `views/property-rules-view.element.ts`, `views/document-rules-view.element.ts`, `Client/localization/en.ts`, `Client/entry.test.ts`
- Test: `can-hide.test.ts`, `property-mandatory.test.ts`, `rule-warnings.test.ts`

**Interfaces — Consumes:** `RuleWarning` of `Client/rules/types.ts` with `propertyKey` and `containerKey` (Task 3), the present `warnings` observable of the rules workspace context. **Produces:**
```ts
export function canHide(propertyType: { validation: { mandatory: boolean } }): boolean;
export function canHideContainer(containerId: string, contentType: {
  containers: Array<{ id: string; parent: { id: string } | null }>;
  properties: Array<{ container?: { id: string } | null; validation: { mandatory: boolean } }>;
}): boolean;                                    // within one content type, a tab includes its groups
/** Of the property settings that are open; undefined while they load. */
export function observePropertyMandatory(workspace: {
  data: Observable<{ validation?: { mandatory: boolean } } | undefined>;   // UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT
}): Observable<boolean | undefined>;
export function propertyWarnings(warnings: RuleWarning[], propertyUnique: string | undefined): RuleWarning[];
export function documentWarnings(warnings: RuleWarning[]): RuleWarning[];   // those without a propertyKey
export function renderWarnings(warnings: RuleWarning[]): TemplateResult | typeof nothing;   // data-mark="dtr-rule-warnings"
```
`<doc-type-rules-not-available reason="docTypeRules_notAvailableMandatory">`: shows the localized `reason`, whose default is that key (text: Global Constraints), in an element with `data-mark="dtr-not-available"`. Both rules views import it, so a control can use the tag without an import.

- [ ] **Step 1: Failing tests.** `canHide` and `canHideContainer`: the same table as `HideEligibilityTests` in `src/test/Umbraco.Community.DocTypeRules.Infrastructure.Tests/Rules/`, case by case. `observePropertyMandatory`: `follows the switch before a save`, `emits only on a change`, `is undefined without data`. Warnings: `a property gets only its own`, `the document type gets its own and those of tabs and groups`, `nothing is rendered without warnings`. `entry.test.ts`: the new key with the exact text.
- [ ] **Step 2:** `npm test`; expected: they fail.
- [ ] **Step 3:** Implement. Both views observe `warnings` and render them above the controls, in the ready state only; the workspace context replaces them after a load and a save already. Render the message as text, never as HTML.
- [ ] **Step 4:** `npm test`, `npm run build`; expected: pass.
- [ ] **Step 5:** Commit `feat: show rule warnings in the document type editor`.

### Task 8: Controls for element types on the Rules tab

**Files:**
- Modify in `Client/rules/`: `extension-types.ts`, `conditions/not-element-type.condition.ts`, `views/rules-view-state.ts`, `views/document-rules-view.element.ts`
- Create: `Client/rules/element-type-controls.ts`
- Test: `conditions/not-element-type.condition.test.ts` (with `condition-base.stub.ts` extended with `umbExtensionsRegistry`), `views/rules-view-state.test.ts`, `element-type-controls.test.ts`

**Interfaces — Produces:**
```ts
// ManifestDocTypeRulesDocumentEditor: meta?: { forElementTypes?: boolean };
export function isForElementTypes(manifest: ManifestDocTypeRulesDocumentEditor): boolean;
export function observeHasElementTypeControls(registry: { byType(type: 'docTypeRulesDocumentEditor'): Observable<…[]> }): Observable<boolean>;
export function rulesViewState(ready: boolean, loadFailed: boolean, isElement?: boolean, hasElementTypeControls?: boolean): RulesViewState;
```
The condition alias stays `DocTypeRules.Condition.NotElementType`.

- [ ] **Step 1: Failing tests.** Condition: `permits an element type when a control is for element types`, `permits when such a control is registered later`, `does not permit an element type without one`, `stays permitted when the control goes away or the type changes` (it latches), `does not permit while the type is unknown`. State: an element type is `element` without such controls; with them it is `loading`, `failed` or `ready` like another type; a type that is not an element type ignores the parameter. `isForElementTypes`: absent meta, `false`, `true`.
- [ ] **Step 2:** `npm test`; expected: the new tests fail.
- [ ] **Step 3:** Implement. For an element type the view passes `isForElementTypes` as `filter` of its `umb-extension-slot`; otherwise it passes no filter.
- [ ] **Step 4:** `npm test`, `npm run build`; expected: pass.
- [ ] **Step 5:** Commit `feat: controls on the Rules tab for element types`.

### Task 9: Rules that point at a property

**Files:**
- Create: `Client/rules/property-key-references.ts`
- Modify: `Client/rules/rules-draft.ts`; `Client/rules/rules-workspace.context.ts` only if `noteAliases` does not get every property at every change
- Test: `Client/rules/rules-draft.test.ts`

**Interfaces — Produces:**
```ts
/** Property keys that a feature stores inside the rules of a property. */
export interface PropertyKeyReference {
  read(section: RuleSection): string[];
  rewrite(section: RuleSection, map: ReadonlyMap<string, string>): RuleSection;   // old key → new key
}
export const propertyKeyReferences: PropertyKeyReference[] = [];   // a feature adds its line here
// RulesDraft: constructor(onChange?: () => void, references: readonly PropertyKeyReference[] = propertyKeyReferences)
```

- [ ] **Step 1: Failing tests** in a new `describe('RulesDraft key references')`, with a test reference on a member `trigger`: `rewrites a key of an unsaved property that has no rules itself`, `uses the latest alias of that property`, `rewrites in a section that itself moves to another key`, `leaves the key of a property that is still there`, `leaves a key it does not know, and one whose alias is gone`, `runs every registered reference`, `remembers aliases after load` (rules loaded again after a save elsewhere), `does not call rewrite when nothing maps`, `does not make a clean draft dirty`. All present `rekey` and held property tests stay green.
- [ ] **Step 2:** `npm test`; expected: the new tests fail.
- [ ] **Step 3:** Implement. Keep a second map with the last alias of every property seen by `noteAliases` and `setProperty`, next to `#edited`: `#edited` also decides which section wins and must keep its meaning. `rekey` builds one old-to-new map from it, for keys that are no longer present and whose alias is, and rewrites the property sections it keeps. Containers are untouched.
- [ ] **Step 4:** `npm test`, `npm run build`; expected: pass.
- [ ] **Step 5:** Commit `feat: rules keep pointing at the right property after a save`.

### Task 10: Browser tests

**Files:**
- Modify: `Marker/marker.js`, `Marker/umbraco-package.json`, `E2E/tests/helpers.ts` (`containers` in `Rules`)
- Create: `Marker/hide-probe.js`, `E2E/tests/property-rules.spec.ts`

**Interfaces — Consumes:** `Backend.createBlockListDataType`, `blockListValue` and the `createDocumentType` options of Task 1 (in `helpers.ts`); context aliases `DocTypeRules.EffectiveRulesContext` and `DocTypeRules.BlockRulesContext`, both with `onApply((rules, target) => …)`; `target.applier.set(feature, [{ propertyKey, view: false }])`; `data-mark` values `dtr-rule-warnings` and `dtr-not-available`.

- [ ] **Step 1: The probe.** `hide-probe.js` is a `workspaceContext` registered twice, `DocTypeRules.E2E.HideProbe.Document` (`Umb.Workspace.Document`) and `DocTypeRules.E2E.HideProbe.Block` (`Umb.Workspace.Block`). In the callback it calls `target.applier.set('E2E', …)` with a `view: false` decision for each property whose rules have `e2eHide: true`, and with `[]` for `undefined`. In `marker.js` the property marker also renders `<doc-type-rules-not-available>`.
- [ ] **Step 2: The tests.** Before an absence is checked, another property of the same page or block must be visible.
  - `a hidden property is not there on first load`: on a page, in a block dialog, in an inline block (rules stored with `putRules` on the document type and on the element type)
  - `a hidden property stays hidden after opening another page of the type and coming back`, and `a page of another type shows all its properties`
  - `a mandatory property is not hidden`
  - `properties appear after 3 seconds when the rules do not arrive`: hold `**/umbraco/doctyperules/api/v1/effective**` open with `page.route`; nothing at 1.5 seconds after the request started, all visible within 5; then let it go: the hidden property disappears
  - `properties appear at once when loading the rules fails` (the route answers 500; visible within 2 seconds of the answer)
  - `opening another page while the rules load leaves nothing hidden that should show`
  - `warnings show and are replaced after a save`: `page.route` on `/document-type/{key}` adds a property warning and a container warning to the `GET` answer and another property warning to the `PUT` answer; the first shows in the property Rules view, the container one on the Rules tab; after a save with a changed rule only the `PUT` warning is left
  - `the text for a mandatory property shows` in the property Rules view
  - `an element type has no Rules tab`
  - blocks, each with the hide probe and a rule switched on and off (a second property of the element type carries `e2eHide`, and the probe also listens for the event of Task 1's probe): `a hidden property in a block stays hidden after the blocks are dragged into another order`, `… in a single block`, `… in a block of a rich text editor, in its dialog`, `… in a block on a page that varies by language, in both languages`, `a block shows its properties when loading its structure fails` (the element type request answers 500). These five were not covered by Task 6's experiment: when one fails after an honest attempt, do not work around it; mark it `test.fixme` with the reason, and report it under "Rulings needed" with the trace. The controller decides between a known limit and the product owner.
- [ ] **Step 3:** `npm run build` in the client folder, restart the test site, run `npx playwright test property-rules`. The code exists, so prove that the tests can fail: with the probe's `set` call commented out, the hide tests fail; restore it.
- [ ] **Step 4:** If a property is not hidden **on first load** only, this is Umbraco issue 21253 (a guard rule added the moment a workspace context appears can be missed). Then let `hold` add the loading rule after the first emission of `structure.ownerContentType`, with a unit test, as the spec says. If a property in a **block** does not follow, stop and report it: Task 6 proved that it does.
- [ ] **Step 5:** `npm run test:e2e`; expected: the whole suite passes and the leftover check finds nothing. Commit `test: browser tests for the property rules groundwork`.

### Task 11: Docs and full verification

**Files:**
- Modify: `docs/extending.md`, `CLAUDE.md`, `CONTRIBUTING.md`, `.github/scripts/check-package.ps1`, `.github/scripts/tests/check-package.tests.ps1`; `README.md` only if it describes something this piece changed (nothing is visible to an editor)

- [ ] **Step 1: `docs/extending.md`.** Container rules of compositions are in the effective rules, own ones win; `canHide: false` and when it is absent; properties without rules can have an entry; the reserved names `canHide`, `hidden`, `readOnly`, `hideForGroups`, `readOnlyForGroups`, `showWhen`, `mandatoryWhen`, of which the first three are dropped on save; `onApply` may run before the document's data is there; `meta.forElementTypes` and the changed condition of the tab; warnings: `containerKey`, where they show. In "Adding a rule": the contributor, the warning provider, the applier and `target`, the block rules context and the key references, all internal. Correct the sentences that this piece makes untrue: `document` and `containers` of a composition do not apply, blocks have no context of their own, the service produces no warnings, change `Merge`, an element type has no document tab.
- [ ] **Step 2: `CLAUDE.md`.** Status line; "Where things are" (`Client/effective`, the new server types, the two probes, `block-guard.spec.ts`, `property-rules.spec.ts`). "Things that bite": only the applier touches the guards; Umbraco clears them in `resetState`, so compare with `getRules()`; effective and stored classes are separate, a typed member of a stored section does not reach the content editor by itself; a new section model goes in the list of `OptionalRulesDocumentFilter` (replaces the present line); a contributor must not change the stored sections, they are cached; the owner content type is known before the data but cannot be tied to a document; the answer of Task 1, with the Umbraco version it was tested on.
- [ ] **Step 3: `CONTRIBUTING.md`.** Remove "Blocks have no context of their own yet". Known limits: the three of the spec (first property of an inline block grid block, rich text blocks only in their dialog, no rules in the blueprint editor), and: a save of the document type without a rule change sends no `PUT`, so warnings are refreshed when the type is opened again. E2E section: the probes and the data types the tests create. Build order of specs 6, 7 and 8.
- [ ] **Step 4: Package check.** Build the client and list `BackOffice/wwwroot/App_Plugins/DocTypeRules`. Add every new lazy-loaded or shared chunk to `$expectedPatterns` with `-????????.js` and to `$complete` in the test: `block-rules.context` for certain, `block-rules.context-token` and others only when they are separate files. Remove patterns of chunks that no longer exist, after checking that their code is in another chunk. Add the case `context token chunk instead of the block rules context chunk` only if both exist. The three files in `Marker/` must not be in the package.
- [ ] **Step 5: Full verification**, with the test site stopped until the browser suite:
  ```
  # src/code/Umbraco.Community.DocTypeRules.BackOffice.Client
  npm ci && npm test && npm run build
  # src
  dotnet build                      # 0 warnings
  dotnet test                       # with DTR_SQLSERVER_CONNECTION and DTR_REQUIRE_SQLSERVER where SQL Server is available; say so if not
  dotnet pack -c Release --output ../artifacts/nuget
  pwsh ../.github/scripts/check-package.ps1 -PackageDirectory ../artifacts/nuget
  pwsh ../.github/scripts/tests/check-package.tests.ps1
  # repo root
  pwsh scripts/check-pending-model-changes.ps1
  dotnet run --project test-sites/Website-V17 --launch-profile single-site
  # client folder, site running: no difference in src/api afterwards
  $env:NODE_TLS_REJECT_UNAUTHORIZED = '0'; npm run generate-client; git diff --exit-code -- src/api
  # src/test/Umbraco.Community.DocTypeRules.E2E
  npm run test:e2e
  ```
  Clear old packages from `artifacts/nuget` first if the package check complains about more than one. Expected: everything passes. Then go through "Done when" of the spec and name the test for each line in the report.
- [ ] **Step 6:** Stop the test site. Commit `docs: property rules groundwork`.
