# Hide Preview / Links Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Two rules on a document type, Hide preview button and Hide links, that take the Save and preview button and the Links box out of the content editor of its pages.

**Architecture:** Two booleans on `DocumentRules` travel through the existing save path; nothing on the server reads them. In the backoffice a control on the Rules tab edits the two members, and one condition, appended to two of Umbraco's own manifests, permits them only once the effective rules of the open page's type are known and do not hide them ("wait, then show").

**Tech Stack:** .NET 10, Umbraco 17 (`[17.0.0,18.0.0)`), NUnit, Umbraco integration tests on SQLite; Lit, Vitest, Playwright.

**Spec:** `docs/superpowers/specs/2026-12-25-04-hide-preview-links-design.md` (GitHub issue #5). Read `CLAUDE.md` ("Rules", "Things that bite") and `docs/extending.md` ("Add a rule inside this package") first. The protection rule (`src/protection`, spec 3) is the model for every step.

## Global Constraints

- Tests first: every production change follows a test that was seen failing.
- Every C# file starts with the licence header; StyleCop and `src/.editorconfig` apply; `dotnet build` in `src` ends with 0 warnings. Classes are `internal sealed` unless they must be public.
- Check the Umbraco source in `C:\forks\Umbraco-CMS-release-17.4.2\Umbraco-CMS-release-17.4.2` before guessing. What this plan says about Umbraco was read, not run: when a test disproves it, fix the approach, ledger a ruling, keep the behaviour of the spec.
- JSON members: `hidePreview`, `hideLinks`. `false` is the same as absent and is not written.
- Nothing on the server enforces or reads these rules. Every text about them says it only tidies the screen and is not access control.
- Wait, then show: while the rules of the page's type are not known, neither the button nor the box is rendered. When loading failed, both are.
- A new manifest alias starts with `DocTypeRules.`.
- No change to `src/effective` or to the public contract in `docs/extending.md` other than listing the two members.
- Stop the test site before `dotnet build` of the solution (it locks files in the site's `bin`). Start it only through the commands in `CLAUDE.md`. Never delete, reset or replace the test site's database (`test-sites/Website-V17/umbraco/Data`); the E2E fixture cleans up what a test creates.
- Server tests: `dotnet test` in `src`. Client tests: `npm test` in `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client` (below: "the client folder").
- Do not push, and do not touch `.claude/`.

## Review Focus

1. Another page opened in the same editor: the condition must turn off before that page's rules arrive, or the previous page's answer shows (Task 3, `Turns_off_when_the_rules_go_back_to_unknown`; Task 4, the page-to-page test).
2. The rules request fails: both must be shown, not hidden for good (Task 3, `Is_permitted_when_loading_failed`; Task 4, the intercepted-route test).
3. A rules section holding only `hidePreview` or only `hideLinks` must be saved, not deleted as empty (Task 1, `Hide_rules_make_the_section_not_empty`).
4. A check for absence right after navigation passes before anything has loaded: every E2E "not there" assertion must come after something that proves the rules arrived (Task 4).
5. A page of a type without the rules must still get both: a broken context or condition hides preview site-wide (Task 4, the "another type has both" assertions).

---

### Task 1: The two members on the rules model and the API

**Files:**
- Modify: `src/code/Umbraco.Community.DocTypeRules.Core/Rules/DocumentRules.cs`
- Modify: `src/code/Umbraco.Community.DocTypeRules.BackOffice/Models/DocumentRulesModel.cs`, `Models/RuleModelMapper.cs`; `Configuration/ConfigureSwaggerOptions.cs` only if the OpenAPI test below fails
- Modify (generated, by the command only): the client folder's `src/api/**`
- Test: `src/test/Umbraco.Community.DocTypeRules.Infrastructure.Tests/Rules/RuleSetSerializerTests.cs`, `src/test/Umbraco.Community.DocTypeRules.BackOffice.Tests/RuleModelMapperTests.cs`, `src/test/Umbraco.Community.DocTypeRules.Integration.Tests/ManagementApi/RulesApiTests.cs`

**Interfaces:**
- Produces: `DocumentRules.HidePreview`, `DocumentRules.HideLinks` (`bool`, get/set, `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]`); the same two on `DocumentRulesModel`; generated type `DocumentRulesModel` with optional `hidePreview`, `hideLinks`.

- [ ] **Step 1: Write the failing tests**, each next to its `Prevent_…` counterpart and shaped like it:
  - `RuleSetSerializerTests`: `Hide_rules_round_trip` (both true → JSON has `"hidePreview":true` and `"hideLinks":true`, and back); `Hide_rules_that_are_off_are_not_written` (JSON contains neither name); `Hide_rules_make_the_section_not_empty` (`new DocumentRules { HidePreview = true }.IsEmpty` is false, same for `HideLinks`, both false → true).
  - `RuleModelMapperTests`: `Hide_rules_map_in_both_directions`, cases `(true,false)`, `(false,true)`, `(true,true)`; assert the prevent members stay false.
  - `RulesApiTests`: `Hide_rules_are_saved_and_returned` (PUT `{ document: { hideLinks: true } }`, GET returns `hideLinks` true and no `hidePreview`; `IDocTypeRulesService` effective rules of the type have `HideLinks` true, `HidePreview` false); `Hide_rules_on_an_element_type_are_rejected`; `Hide_rules_are_optional_in_the_openapi_document` (the schema's `Required` has neither name).
- [ ] **Step 2: Run** `dotnet test` in `src`. Expected: does not compile (`HidePreview` unknown).
- [ ] **Step 3: Add the members** to `DocumentRules` (and to `IsEmpty`), `DocumentRulesModel` and both directions of `RuleModelMapper`, with XML docs like their neighbours ("…whether the preview button is not shown in the content editor of this document type").
- [ ] **Step 4: Run** `dotnet build` then `dotnet test` in `src`. Expected: 0 warnings; all pass. If only the OpenAPI test fails, extend `OptionalRulesDocumentFilter` and rerun.
- [ ] **Step 5: Regenerate the client.** Start the test site (`dotnet run --project test-sites/Website-V17 --launch-profile single-site`, in the background), wait for `https://localhost:44401`, then in the client folder `NODE_TLS_REJECT_UNAUTHORIZED=0 npm run generate-client`. Stop the site. Expected: `git diff --stat` shows only files under `src/api`, adding `hidePreview?: boolean` and `hideLinks?: boolean` to `DocumentRulesModel`.
- [ ] **Step 6: Run** `npm test` and `npm run build` in the client folder. Expected: pass.
- [ ] **Step 7: Commit** `feat: hidePreview and hideLinks on the document rules`.

### Task 2: The switches on the Rules tab

**Files (client folder, `src/`):**
- Create: `display/display-members.ts`, `display/display-members.test.ts`, `display/display-editor.element.ts`, `display/manifests.ts`, `display/manifests.test.ts`
- Modify: `manifests.ts`, `entry.test.ts`, `localization/en.ts`, `protection/manifests.ts` (weight only)

**Interfaces:**
- Consumes: `RuleSection` from `rules/rules-draft.js`; `UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT` (`document` observable, `setDocument`); generated `hidePreview`, `hideLinks`.
- Produces: `type DisplayMember = 'hidePreview' | 'hideLinks'`; `readDisplay(document: RuleSection | undefined): Record<DisplayMember, boolean>`; `displayChange(member: DisplayMember, on: boolean): RuleSection`; `manifests` exported from `display/manifests.ts` (Task 3 adds to it); switches with `data-mark="dtr-hide-preview"` and `data-mark="dtr-hide-links"`.

- [ ] **Step 1: Write the failing tests.**
  - `display-members.test.ts`, mirroring `protection/protection-members.test.ts`: `readDisplay(undefined)` is both false; only `true` counts as on; `displayChange('hideLinks', true)` is `{ hideLinks: true }`; `displayChange('hideLinks', false)` is `{ hideLinks: undefined }`.
  - `display/manifests.test.ts`: `manifests` contains `{ type: 'docTypeRulesDocumentEditor', alias: 'DocTypeRules.DocumentEditor.Display' }`.
  - `entry.test.ts`: add `'registers the display control'`; append to the expected text keys, in this order: `displayHeadline`, `hidePreview`, `hidePreviewDescription`, `hideLinks`, `hideLinksDescription`; add `'shows the protection control before the display control'` (the protection manifest's `weight` is greater than the display manifest's).
- [ ] **Step 2: Run** `npm test`. Expected: the new tests fail (module not found, keys missing).
- [ ] **Step 3: Implement.**
  - `display-members.ts` as specified.
  - `display-editor.element.ts`: element `doc-type-rules-display-editor`, a copy in shape of `protection/protection-editor.element.ts` with headline term `docTypeRules_displayHeadline` and the two members and marks above.
  - `display/manifests.ts`: the control, `weight: 100`. Give the protection control `weight: 200`.
  - `manifests.ts`: add `displayManifests` after `protectionManifests`.
  - `en.ts`, exact texts:
    - `displayHeadline`: `Content editor`
    - `hidePreview`: `Hide preview button`
    - `hidePreviewDescription`: `The Save and preview button is not shown on pages of this type. This only tidies the screen: a preview address that someone already has keeps working.`
    - `hideLinks`: `Hide links`
    - `hideLinksDescription`: `The Links box on the Info tab is not shown on pages of this type. This only tidies the screen: the address of a page can still be seen elsewhere, for example in a link picker.`
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: pass.
- [ ] **Step 5: Commit** `feat: switches for hide preview and hide links on the Rules tab`.

### Task 3: The condition that waits for the rules

**Files (client folder, `src/`):**
- Create: `display/shown-by-rules.ts`, `display/shown-by-rules.test.ts`, `display/not-hidden-by-rules.condition.ts`, `display/not-hidden-by-rules.condition.test.ts`, `display/append-conditions.ts`, `display/append-conditions.test.ts`
- Modify: `display/manifests.ts`, `display/manifests.test.ts`, `entry.ts`, `entry.test.ts`

**Interfaces:**
- Consumes: `UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT` from `effective/effective-rules.context-token.js` (`rules: Observable<EffectiveRules | undefined>`, `loadFailed: Observable<boolean>`); `EffectiveRules` from `rules/types.js`; the test stub `rules/conditions/condition-base.stub.ts`.
- Produces:
  - `type DisplayRule = 'preview' | 'links'`
  - `shownByRules(rule: DisplayRule, rules: EffectiveRules | undefined, loadFailed: boolean): boolean`
  - condition alias `DocTypeRules.Condition.NotHiddenByRules`, config `{ alias, rule: DisplayRule }`, class `NotHiddenByRulesCondition` exported also as `api`, with the global `UmbExtensionConditionConfigMap` entry `docTypeRulesNotHiddenByRules`
  - `HIDEABLE: Array<{ alias: string; rule: DisplayRule }>` and `appendDisplayConditions(registry: { appendCondition(alias: string, condition: unknown): void }): void`

- [ ] **Step 1: Write the failing tests.**
  - `shown-by-rules.test.ts`, one case per row of the spec's Behaviour table, for both rules: unknown rules and not failed → false; rules without a `document` section → true; `document: { hidePreview: true }` → `preview` false, `links` true; `document: { hideLinks: true }` → the reverse; `loadFailed` with unknown rules → true; a member that is `false` → true.
  - `not-hidden-by-rules.condition.test.ts`, with the stub and a fake context built from `UmbObjectState` / `UmbBooleanState` (pattern: `rules/conditions/not-element-type.condition.test.ts`):
    - `Is_not_permitted_before_the_rules_are_known`
    - `Is_permitted_once_rules_without_the_member_arrive`
    - `Is_not_permitted_when_the_type_hides_it` (and the other rule's condition on the same rules is permitted)
    - `Is_permitted_when_loading_failed`
    - `Turns_off_when_the_rules_go_back_to_unknown`, then on again when the next rules arrive
    - `Is_not_permitted_without_the_context` (the context map is empty; and after the context is taken away)
  - `append-conditions.test.ts`: the calls are exactly `['Umb.WorkspaceAction.Document.SaveAndPreview', { alias, rule: 'preview' }]` and `['Umb.WorkspaceInfoApp.Document.Links', { alias, rule: 'links' }]`, with two distinct config objects.
  - `display/manifests.test.ts`: contains `{ type: 'condition', alias: 'DocTypeRules.Condition.NotHiddenByRules' }`.
  - `entry.test.ts`: `onInit` calls `appendCondition` with `'Umb.WorkspaceInfoApp.Document.Links'` and `{ alias: 'DocTypeRules.Condition.NotHiddenByRules', rule: 'links' }`, after `registerMany`.
- [ ] **Step 2: Run** `npm test`. Expected: the new tests fail.
- [ ] **Step 3: Implement.**
  - `shownByRules`: `loadFailed || (rules !== undefined && rules.document?.[member] !== true)`, member `hidePreview` for `preview`, `hideLinks` for `links`.
  - The condition: in the `consumeContext` callback observe the context's `rules` and `loadFailed` merged (`mergeObservables` from `observable-api`, which loads in Vitest) and set `this.permitted = shownByRules(this.config.rule, rules, loadFailed)`; without a context set it to false. It never latches.
  - `append-conditions.ts` and `entry.ts` like their protection counterparts (a new config object per call; after `registerMany`).
  - The condition manifest with a lazy `api` import.
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: pass.
- [ ] **Step 5: Commit** `feat: hide the preview button and the links box by the rules of the page's type`.

### Task 4: Browser tests

**Files:**
- Create: `src/test/Umbraco.Community.DocTypeRules.E2E/tests/display.spec.ts`
- Modify: `src/test/Umbraco.Community.DocTypeRules.E2E/tests/helpers.ts` (the `Rules` type if it lists document members; new locators)

**Interfaces:**
- Consumes: the switches' `data-mark`s; `test`, `Backend` (`createDocumentType`, `createPage`, `putRules`), `openDocument`, `openDocumentType`, `openRulesTab`, `saveWithRules`, `treeItemLink` from `helpers.ts`.
- Produces in `helpers.ts`: `displaySwitch(page, rule: 'preview' | 'links'): Locator`; `previewButton(page): Locator` and `linksBox(page): Locator` (Umbraco's `umb-save-and-preview-workspace-action` and `umb-document-links-workspace-info-app`; confirm the tags in the source or the running site); `infoTab(page)`; `waitForEffectiveRules(page): Promise<Response>` (a response of `GET …/doctyperules/api/v1/effective`).

- [ ] **Step 1: Build the package and start the test site** as in `CLAUDE.md` (client `npm run build` first). It keeps running for this task and is stopped at its end.
- [ ] **Step 2: Write the tests.** Each "not there" assertion is `toHaveCount(0)` and comes after the effective rules response for that page was awaited (start waiting before the navigation) and after a control that is always there is visible (the Save button; on the Info tab the box "General"). The Links box is checked on the Info tab.
  - `the switches save with the document type`: both off; switch both on; `saveWithRules`; reload; both on; `backend.getRules` has `hidePreview` and `hideLinks` true.
  - `a page of a type with both rules has no preview button and no links box, another page has both`.
  - `hide preview alone leaves the links box, and hide links alone leaves the preview button` (two types, rules set with `backend.putRules`).
  - `going from a page with the rules to one without and back shows the right thing each time`: open the first by URL, the second and the first again by clicking them in the tree (same editor); no page reload in between.
  - `a new page of a type with hide preview has no preview button before it is saved`: open the create URL of that type under the root (see how Umbraco's create route is built in the source; the type must be allowed at root).
  - `switching the rules off in Settings brings both back`: through the Rules tab in the Settings section, then open the page in the Content section again.
  - `both are shown when the rules cannot be loaded`: `page.route` aborts `**/doctyperules/api/v1/effective**` on a type that has both rules; both are visible. This test expects the console warning of the loader; see how `browserErrors` in `helpers.ts` treats warnings and allow exactly that one if it fails the test.
- [ ] **Step 3: Prove the tests can fail.** In the client folder, make `shownByRules` return `true` always, rebuild, run `npx playwright test tests/display.spec.ts`: the "no preview button" tests fail. Make it return `loadFailed` only: the "another page has both" assertions fail. Restore, rebuild.
- [ ] **Step 4: Run** `npm run test:e2e` (the whole suite). Expected: all pass, the protection tests included.
- [ ] **Step 5: Stop the test site. Commit** `test: browser tests for hide preview and hide links`.

### Task 5: Package check, docs and full verification

**Files:**
- Modify: `.github/scripts/check-package.ps1`, `.github/scripts/tests/check-package.tests.ps1`
- Modify: `README.md`, `docs/extending.md`, `CONTRIBUTING.md`, `CLAUDE.md`, the spec (status line; an "As built" section if anything differed)

- [ ] **Step 1: Package check, test first.** Add the two new chunks to the tests' fixture and expected list (`display-editor.element-????????.js`, `not-hidden-by-rules.condition-????????.js`; plus any other new chunk the client build emits for `display/`), run `pwsh .github/scripts/tests/check-package.tests.ps1` (fails), add them to `check-package.ps1`, run again (passes).
- [ ] **Step 2: Docs.**
  - README: status line names two working rules; a section "Hide preview button and Hide links" after the protection section: where the switches are, what disappears, the "wait" in one sentence, **not access control**, and the limits from the spec's Known limits (preview address keeps working; address visible in link pickers and the redirect dashboard; an open editor follows a rule change after leaving the Content section or a refresh; other packages' own preview buttons are not hidden).
  - `docs/extending.md`: `hidePreview` and `hideLinks` in the list of `document` members, same wording pattern as the prevent members; the sentence in the intro that names the shipped rules.
  - CONTRIBUTING.md: wherever the built rules or the known limits are listed.
  - CLAUDE.md: status paragraph; `src/display` in "Where things are" with `tests/display.spec.ts`; in "Things that bite" only what actually bit during Tasks 1 to 4.
- [ ] **Step 3: Full verification**, site stopped, each from a fresh build, output read:
  - client folder: `npm ci && npm test && npm run build`
  - `src`: `dotnet build` (0 warnings), `dotnet test`
  - `src`: `dotnet pack -c Release --output ../artifacts/nuget` into an emptied `artifacts/nuget`, then `pwsh ../.github/scripts/check-package.ps1 -PackageDirectory ../artifacts/nuget`
  - repo root: `pwsh scripts/check-pending-model-changes.ps1` (expected: no pending changes; this piece has no migration)
- [ ] **Step 4: Commit** `docs: hide preview and hide links`.
