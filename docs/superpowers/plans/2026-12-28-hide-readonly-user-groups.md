# Hide and read-only per user group Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the person who builds the site hide a property, tab or group for user groups, and make a property read-only for user groups, on pages and inside blocks (issue #7).

**Architecture:** The group lists are typed members of the stored property and container rules. On `GET /effective` a contributor resolves them against the current user's groups into `hidden` / `readOnly`, so the lists never reach the content editor. In the content editor one feature turns those into decisions for the groundwork's `PropertyRuleApplier`, which gets `removeContainers` for tabs and groups. Two controls on the Rules tabs edit the lists with a shared picker fed by a new `GET /user-groups`.

**Tech Stack:** .NET 10, Umbraco 17, System.Text.Json, NUnit + Moq, Umbraco integration tests; Lit, Vite, Vitest; Playwright.

**Spec:** `docs/superpowers/specs/2026-12-25-06-hide-readonly-user-groups-design.md`, on top of `docs/superpowers/specs/2026-12-27-05a-property-rules-groundwork-design.md` (its "Corrections from planning" and "As built" win over its earlier text). Read both, and `CLAUDE.md` ("Things that bite"), before a task.

Paths below are short: `Core` = `src/code/Umbraco.Community.DocTypeRules.Core`, likewise `Infrastructure`, `BackOffice`; `Client` = `src/code/Umbraco.Community.DocTypeRules.BackOffice.Client/src`; `Tests.Infra`, `Tests.BackOffice`, `Tests.Integration` = `src/test/Umbraco.Community.DocTypeRules.{Infrastructure.Tests,BackOffice.Tests,Integration.Tests}`; `E2E` = `src/test/Umbraco.Community.DocTypeRules.E2E`.

## Global Constraints

- Tidy-screen feature, not access control. Every text about it says so. No server enforcement, no bypass for administrators.
- Restrictive wins: a rule applies when at least one of the user's groups is in its list.
- User groups are stored by alias. An alias is a non-empty string of at most 255 characters. Aliases are compared with `StringComparer.OrdinalIgnoreCase`, on save (duplicates) and against the user's groups.
- A mandatory property is never hidden, and neither is a tab or group that holds one. It can be read-only. A property with a validation pattern can be hidden.
- When the rules cannot be loaded, nothing is hidden and nothing is read-only.
- Member names: stored `hideForGroups`, `readOnlyForGroups`; effective `hidden`, `readOnly`. Manifest aliases start with `DocTypeRules.`: `DocTypeRules.PropertyEditor.UserGroups`, `DocTypeRules.DocumentEditor.Containers`, `DocTypeRules.WorkspaceContext.GroupRules.Document`, `DocTypeRules.WorkspaceContext.GroupRules.Block`. Feature name for the applier: `Groups`.
- Exact texts: "Hiding tidies the screen. It does not protect the value." · "Not available for a mandatory property." (exists) · "This rule is ignored: the property is mandatory." · "Tabs and groups could not be hidden on this Umbraco version." · "<alias> (unknown)".
- Another session builds conditional display from the same `main` and touches the same shared files (`PropertyRules`, effective classes and models, `RuleModelMapper`, `property-rule-applier.ts`, `manifests.ts`, `en.ts`, `check-package.ps1`, `docs/extending.md`, `CLAUDE.md`, README). Add lines; never reorder or reformat. Do not change the groundwork's public shapes (`onApply`, `set`, the target, the two contexts).
- Tests first. StyleCop, licence header on every C# file, `internal sealed`, `dotnet build` ends with 0 warnings.
- Feature contexts are registered with the class itself (`api: Class`), never an import.
- Commit after every task; never add `.claude/`; no push, no pull request.
- Test site: `https://localhost:44401`, this worktree's own database. Stop only processes this session started. After a client rebuild restart the site before E2E.

## Review Focus

1. **A user in no listed group, or with rules that fail to load:** every property and tab shows and is editable. (Task 2 contributor tests; Task 6 `groupDecisions(undefined)`.)
2. **A tab with the same name on the type and on a composition, hidden on one of them:** the other type's properties and the tab stay. (Task 5 applier test with two content types; Task 10 browser test.)
3. **A hidden property with a client validation message inside a removed tab:** no uncaught error in the console, and publish is not blocked by the message. (Task 5 rejection listener; Task 10.)
4. **A stored alias whose group was deleted, or differs in casing:** shown as "<alias> (unknown)" only when really unknown, kept on save, and a warning names it. (Task 3 provider, Task 7 options.)
5. **Another document opened in the same workspace after a tab was removed:** the new document shows its own tabs; nothing of the previous removal lingers. (Task 5 "starts over for a new structure" test; Task 10.)

## File Structure

Server
- `Core/Rules/PropertyRules.cs`, `ContainerRules.cs`, `EffectivePropertyRules.cs`, `EffectiveContainerRules.cs`: new members.
- `Core/Groups/GroupAliases.cs`: normalising, validating and matching alias lists (pure).
- `Infrastructure/Groups/GroupRulesContributor.cs`, `GroupRulesWarningProvider.cs`.
- `BackOffice/Models/*`: members on four models, `UserGroupModel.cs`, `UserGroupsResponseModel.cs`; `RuleModelMapper.cs`.
- `BackOffice/Controllers/GetUserGroupsController.cs`.

Client (`Client/groups`, new folder; everything of this feature except the applier)
- `group-decisions.ts`: effective rules to decisions and container keys (pure).
- `group-rules.context.ts`: the two feature contexts. `containers-unsupported.ts`: once-per-session notification.
- `user-groups.ts`: loads and caches the groups. `user-group-options.ts`: picker value handling (pure). `user-group-input.element.ts`.
- `property-groups-editor.element.ts`, `containers-editor.element.ts`, `containers-list.ts` (pure), `manifests.ts`.
- `Client/effective/property-rule-applier.ts`: `removeContainers`. `Client/effective/removed-container-rejections.ts`: the `unhandledrejection` listener.
- `Client/rules/views/render-warnings.ts`: styling.

---

### Task 1: Stored members, validation and API models

**Files:**
- Create: `Core/Groups/GroupAliases.cs`; Test: `Tests.Infra/Groups/GroupAliasesTests.cs`
- Modify: `Core/Rules/PropertyRules.cs`, `Core/Rules/ContainerRules.cs`, `Infrastructure/Rules/DocTypeRulesService.cs` (`Normalize`, `Validate`), `BackOffice/Models/PropertyRulesModel.cs`, `ContainerRulesModel.cs`, `RuleModelMapper.cs`
- Test: `Tests.Infra/Rules/RuleSetSerializerTests.cs`, `Tests.Infra/Rules/DocTypeRulesServiceTests.cs`, `Tests.BackOffice/RuleModelMapperTests.cs`, `Tests.Integration/ManagementApi/RulesApiTests.cs`

**Interfaces:**
- Produces:
  - `PropertyRules.HideForGroups`, `PropertyRules.ReadOnlyForGroups`, `ContainerRules.HideForGroups`: `List<string>?`, each with `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]` (the serializer has no global null handling). Same members and attribute on `PropertyRulesModel` and `ContainerRulesModel`.
  - `internal static class GroupAliases` with `const int MaximumLength = 255`, `static List<string>? Normalize(List<string>? aliases)` (removes duplicates ignoring case, keeps the first spelling and the order, returns `null` for null or empty; it does not trim or drop invalid ones), `static bool IsValid(string alias)` (not null, not white space, length ≤ 255), `static bool AppliesTo(IEnumerable<string>? aliases, IReadOnlyCollection<string> userGroupAliases)`.

- [ ] **Step 1: Failing unit tests.** `GroupAliasesTests`: `Normalize(["a","A","b"])` → `["a","b"]`; `Normalize([])` and `Normalize(null)` → `null`; `IsValid("")`, `IsValid("  ")`, `IsValid(new string('x', 256))` false, `IsValid(new string('x', 255))` true; `AppliesTo(["Editor"], ["editor","writer"])` true, `AppliesTo(["admin"], ["editor"])` false, `AppliesTo(null, ["editor"])` false. `RuleSetSerializerTests`: a property section with only `hideForGroups: ["editor"]` round-trips and is not `IsEmpty`; the same for `readOnlyForGroups` and for a container; a section without the lists serializes without the member names. `RuleModelMapperTests`: the three lists survive `ToRules` and `ToResponse`.
- [ ] **Step 2: Failing service tests** in `DocTypeRulesServiceTests`: `SaveAsync` with `hideForGroups: ["a","A"]` stores `["a"]`; with `[]` stores no member (and a set holding only that is deleted, as an empty set is today); with `[""]` or a 256-character alias returns `SaveRulesStatus.Invalid` with the error `The property {key} names a user group alias that is empty or longer than 255 characters.` (container: `The tab or group {key} names …`); an alias of a group that does not exist is saved; a hide list on a mandatory property is saved.
- [ ] **Step 3: Run** `dotnet test src --filter "FullyQualifiedName~GroupAliases|FullyQualifiedName~RuleSetSerializer|FullyQualifiedName~RuleModelMapper|FullyQualifiedName~DocTypeRulesServiceTests"`. Expected: the new tests fail to compile or fail.
- [ ] **Step 4: Implement.** Members and `IsEmpty` (empty only when `Extra` is empty and every list is null or empty); `Normalize` in the service applies `GroupAliases.Normalize` to the three lists next to the `EffectiveOnlyMembers` lines; `Validate` adds the errors; mapper copies the lists in both directions.
- [ ] **Step 5: Integration test** in `RulesApiTests`: `PUT` with `properties[key].hideForGroups`, `readOnlyForGroups` and `containers[key].hideForGroups` answers 200 and `GET` returns them; `PUT` with an empty alias answers 400.
- [ ] **Step 6: Run** `dotnet build src` (0 warnings) and `dotnet test src`. Expected: PASS.
- [ ] **Step 7: Commit** `feat: store user group lists on property and container rules`.

### Task 2: Effective members and the contributor

**Files:**
- Create: `Infrastructure/Groups/GroupRulesContributor.cs`; Test: `Tests.Infra/Groups/GroupRulesContributorTests.cs`
- Modify: `Core/Rules/EffectivePropertyRules.cs`, `EffectiveContainerRules.cs`, `BackOffice/Models/EffectivePropertyRulesModel.cs`, `EffectiveContainerRulesModel.cs`, `RuleModelMapper.cs`, `Infrastructure/InfrastructureComposer.cs`
- Test: `Tests.BackOffice/RuleModelMapperTests.cs`, `Tests.Infra/ProviderRegistrationTests.cs`, `Tests.Integration/ManagementApi/EffectiveRulesApiTests.cs`, `Tests.Integration/ManagementApi/RulesApiTests.cs` (OpenAPI)

**Interfaces:**
- Consumes: Task 1 members and `GroupAliases.AppliesTo`; `IEffectiveRulesContributor.Apply(EffectiveRules effective, EffectiveRulesContext context)`; `HideEligibility.CanHide(PropertyGroup, IContentTypeBase owner)`.
- Produces: `EffectivePropertyRules.Hidden`, `.ReadOnly`, `EffectiveContainerRules.Hidden`: `bool`. On the two models the same, each with `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]`. JSON: `hidden: true`, `readOnly: true`, absent when false. `internal sealed class GroupRulesContributor : IEffectiveRulesContributor`, registered with `AddSingleton<IEffectiveRulesContributor, GroupRulesContributor>()`.

- [ ] **Step 1: Failing contributor tests**, each building `EffectiveRules` and `EffectiveRulesContext` by hand (mock `IContentType` with `PropertyGroups`, `CompositionPropertyGroups`, `ContentTypeComposition`):
  - user in a listed group: property `Hidden`; user in none: not `Hidden`, not `ReadOnly`;
  - user in two groups, one listed for hide and the other for read-only: both `Hidden` and `ReadOnly` are true (the client lets hidden win);
  - alias casing differs: still applies;
  - property with `CanHide == false` and a hide list that applies: `Hidden` false; its read-only list still gives `ReadOnly` true;
  - container whose group holds a mandatory property, and a tab whose child group does: `Hidden` false; without one: `Hidden` true;
  - a container of a composition is judged with the composition as owner (the type or composition whose `PropertyGroups` has the key; no owner found: not hidden);
  - a stored section whose key has no effective entry gets one;
  - the stored sections of the context are not changed (same list instances, same content).
- [ ] **Step 2: Run** `dotnet test src --filter FullyQualifiedName~GroupRulesContributor`. Expected: FAIL (type missing).
- [ ] **Step 3: Implement** the members, the mapper lines and the contributor. It writes only `effective.Properties` and `effective.Containers`.
- [ ] **Step 4: Mapper and registration tests**: `ToModel(EffectiveRules)` carries the three booleans; `ProviderRegistrationTests` (or the composer test next to it) resolves one `IEffectiveRulesContributor` of this type.
- [ ] **Step 5: Integration tests** in `EffectiveRulesApiTests`: two users in different groups (use `AuthenticateInNewGroupAsync(Constants.Applications.Content, …)` twice, with the rules stored through `IDocTypeRulesService` before) get different `GET /effective` answers for the same type: `hidden: true` for the listed one, no `hidden` member for the other, and neither answer has `hideForGroups` or `readOnlyForGroups`; a hide list on a property of a composition gives `hidden: true` on the type that uses it; a mandatory property with a hide list has `canHide: false` and no `hidden`.
- [ ] **Step 6: OpenAPI assertion** in `RulesApiTests`, next to the existing ones for `DocumentRulesModel`: for the schemas of `EffectivePropertyRulesModel` and `EffectiveContainerRulesModel`, `Required` has no `hidden` and no `readOnly`. Add a second test that fails when a model is missing from the filter's list: every type in `BackOffice.Models` with a property that has `JsonIgnoreCondition.WhenWritingDefault` has none of those properties in its schema's `Required`.
- [ ] **Step 7: Run** `dotnet build src` and `dotnet test src`. Expected: PASS, 0 warnings.
- [ ] **Step 8: Commit** `feat: resolve user group rules into hidden and read-only for the current user`.

### Task 3: Warnings, `GET /user-groups`, generated client

**Files:**
- Create: `Infrastructure/Groups/GroupRulesWarningProvider.cs`, `BackOffice/Controllers/GetUserGroupsController.cs`, `BackOffice/Models/UserGroupModel.cs`, `UserGroupsResponseModel.cs`
- Modify: `Infrastructure/InfrastructureComposer.cs`; `Client/api/*` (generated, never by hand)
- Test: `Tests.Infra/Groups/GroupRulesWarningProviderTests.cs`, `Tests.Integration/ManagementApi/UserGroupsApiTests.cs`, `Tests.Integration/ManagementApi/RuleWarningsApiTests.cs`

**Interfaces:**
- Consumes: `IRuleWarningProvider.GetWarnings(DocTypeRuleSet rules, IContentType contentType)`, `RuleWarning(Code, Message, PropertyKey, ContainerKey)`, `IUserGroupService.GetAllAsync(int skip, int take)`.
- Produces:
  - `GroupRulesWarningProvider(IUserGroupService userGroupService)`, singleton. The interface is synchronous, so it blocks on `GetAllAsync(0, int.MaxValue)`, and only when the set names at least one alias. Codes and messages: `unknownUserGroup` → `The user group "{alias}" does not exist.` (one per section and alias, across both lists of a property without repeating an alias); `hideIgnoredMandatory` → `This rule is ignored: the property is mandatory.` for a property, `This rule is ignored: the tab or group holds a mandatory property.` for a container.
  - `GET /user-groups`, action `GetUserGroups` (operation id `getUserGroups`), `[Authorize(Policy = AuthorizationPolicies.TreeAccessDocumentTypes)]`, answers `UserGroupsResponseModel { Items: UserGroupModel[] }` with `UserGroupModel { Alias, Name }`, ordered by name. Derives from `DocTypeRulesControllerBase`.
  - Generated client: `getUserGroups`, `UserGroupsResponseModel`, `UserGroupModel`, and the new members on the four rules models.

- [ ] **Step 1: Failing provider tests** (mock `IUserGroupService`): unknown alias on a property and on a container, each naming the alias and the key; an alias that exists with other casing gives none; a hide list on a mandatory property gives `hideIgnoredMandatory` with `PropertyKey`, on a container with a mandatory property with `ContainerKey`; a read-only list on a mandatory property gives none; a set without lists does not call the service.
- [ ] **Step 2: Run** `dotnet test src --filter FullyQualifiedName~GroupRulesWarningProvider`. Expected: FAIL.
- [ ] **Step 3: Implement** the provider and register it.
- [ ] **Step 4: Failing integration tests.** `UserGroupsApiTests : RulesApiTestBase<GetUserGroupsController>`: a user with only the Settings section gets 200 and the list holds `{ alias: "admin", name: "Administrators" }` and the user's own new group; a user with only the Content section gets 403. `RuleWarningsApiTests` gets one fixture-independent test: `PUT` with `hideForGroups: ["dtrNoSuchGroup"]` returns a warning with code `unknownUserGroup` and the property key.
- [ ] **Step 5: Implement** the controller and models. Run `dotnet build src` and `dotnet test src`. Expected: PASS, 0 warnings.
- [ ] **Step 6: Regenerate the client.** Build the client once so the site starts (`npm ci && npm run build` in the client project), start the test site (`dotnet run --project test-sites/Website-V17 --launch-profile single-site`, in the background), then in the client project `$env:NODE_TLS_REJECT_UNAUTHORIZED = '0'; npm run generate-client`. Expected: `src/api` gains `getUserGroups` and the members; `npm test` still passes. Stop the site.
- [ ] **Step 7: Commit** `feat: rule warnings for user groups and the user groups endpoint`.

### Task 4: Warnings list styling

**Files:**
- Modify: `Client/rules/views/render-warnings.ts`, `document-rules-view.element.ts`, `property-rules-view.element.ts`

**Interfaces:**
- Produces: `renderWarnings(warnings)` keeps its signature and the `data-mark="dtr-rule-warnings"` on the list; each item starts with `<uui-icon name="icon-alert">`; `export const warningStyles` (a Lit `css` block: no bullets, the warning colour `--uui-color-warning-standalone` on the icon, a `--uui-color-warning` left border, space below) that both views add to their `styles`. The list gets `role="status"`.

- [ ] **Step 1: Implement** as above. Lit does not load in Vitest, so the browser test of Task 10 ("a warning shows with its icon") is this task's test; `rule-warnings.test.ts` keeps covering the filtering.
- [ ] **Step 2: Run** `npm test` and `npm run build` in the client project. Expected: PASS.
- [ ] **Step 3: Commit** `feat: show rule warnings as warnings`.

### Task 5: `removeContainers` in the applier

**Files:**
- Create: `Client/effective/removed-container-rejections.ts`; Test: `removed-container-rejections.test.ts`
- Modify: `Client/effective/property-rule-applier.ts`; Test: `property-rule-applier.test.ts`

**Interfaces:**
- Consumes: Umbraco's `structure.contentTypes` (observable), `structure.getContentTypes()`, `structure.whenLoaded()`, `structure.removeContainer(contentTypeUnique, containerId, { preventRemovingProperties: true })` (read in 17.4.2: it throws `Could not find the Content Type to remove container from` when the type is not there; it also removes child containers).
- Produces:
  - `removeContainers(feature: string, containerKeys: string[], options?: { onUnsupported?: () => void }): void` on `PropertyRuleApplier`. Replaces the feature's containers; `[]` takes its property rules away. Same feature-name check as `set`, and both now also refuse a name with `/`.
  - View rules for the properties of those containers (and of the groups inside a tab) with the unique `DocTypeRules.<feature>/containers.<propertyKey>`, so `set` of the same feature never removes them and they never collide with a feature's own uniques.
  - `handleRemovedContainerRejections(target: Pick<Window, 'addEventListener'> = window): void` (installs once) and `markContainerRemoved(containerId: string): void` in `removed-container-rejections.ts`.

Behaviour to build, each a test with a fake structure (a `contentTypes` state, `getContentTypes`, `whenLoaded`, optional `removeContainer`) and the existing fake guards:
- [ ] **Step 1: Failing applier tests.**
  - present container: its properties get view rules at once, and after `whenLoaded` settles `removeContainer(ownerUnique, key, { preventRemovingProperties: true })` is called once, with the unique of the content type that holds the container (a composition's for a composition's container);
  - a tab: the properties of its groups are hidden too;
  - already gone (not in any content type): no call, no error, and the property rules of an earlier pass stay (the applier remembers the container ids it saw per container key, so it still knows the properties after the removal);
  - a later emission of `contentTypes` in which the container is back (compositions load later, blocks reload): removed again;
  - two content types with a tab of the same name, one key hidden: only that key is removed, only that type's properties are hidden;
  - a container with a property whose rules say `canHide: false`: nothing removed, nothing hidden for it;
  - method missing: properties hidden, `console.error` once for the whole page (module flag), `onUnsupported` called once per `removeContainers` call that needed it;
  - method throws (or rejects): properties stay hidden, one `console.error`, `onUnsupported` not called, and the next emission tries again;
  - `whenLoaded` never settles: property rules are there, `removeContainer` is not called;
  - `removeContainers(feature, [])` after a removal: the feature's `/containers.` rules are gone; `set(feature, …)` in between leaves them;
  - starts over for a new structure content: after the content types were replaced by another document type's, the remembered ids of containers that are not wanted any more are dropped;
  - a successful removal calls `markContainerRemoved` for the container and its child ids;
  - after `destroy()`: no subscription, no call.
- [ ] **Step 2: Failing listener tests**: a rejection whose reason is an `Error` with the message `Could not find the declared container of id "<id>" for property with alias: "x"` gets `preventDefault()` when `<id>` was marked, not when it was not; any other reason is left alone; installing twice adds one listener.
- [ ] **Step 3: Run** `npx vitest run src/effective`. Expected: the new tests FAIL.
- [ ] **Step 4: Implement.** The applier subscribes to `structure.contentTypes` on the first `removeContainers` and unsubscribes in `destroy`. It calls `handleRemovedContainerRejections()` on the first removal. No timer: when the structure never loads, the hidden properties are the fallback the spec asks for.
- [ ] **Step 5: Run** `npx vitest run src/effective` and `npm test`. Expected: PASS (the groundwork's applier tests unchanged).
- [ ] **Step 6: Commit** `feat: the applier removes tabs and groups from the editor's structure`.

### Task 6: The feature in the content editor

**Files:**
- Create: `Client/groups/group-decisions.ts`, `group-rules.context.ts`, `containers-unsupported.ts`, `manifests.ts`; Tests: `group-decisions.test.ts`, `group-rules.context.test.ts`, `containers-unsupported.test.ts`, `manifests.test.ts`
- Modify: `Client/manifests.ts` (append `...groupManifests`), `Client/localization/en.ts` (append `containersUnsupported: 'Tabs and groups could not be hidden on this Umbraco version.'`)

**Interfaces:**
- Consumes: `ApplyEffectiveRules`, `target.applier.set`, `target.applier.removeContainers` (Task 5), `UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT`, `UMB_DOCTYPE_BLOCK_RULES_CONTEXT`, generated `hidden` / `readOnly` (Task 3).
- Produces:
  - `export const GROUP_RULES_FEATURE = 'Groups'`;
  - `groupDecisions(rules: EffectiveRules | undefined): { decisions: PropertyRuleDecision[]; containers: string[] }`: per property `view: false` when `hidden`, `write: false` when `readOnly`, both when both, no culture; `containers` the keys with `hidden`; empty for `undefined`;
  - `applyGroupRules(rules, target, onUnsupported)`: `set` then `removeContainers`, always both, also for `undefined`;
  - `notifyContainersUnsupportedOnce(notify: () => void, storage: Pick<Storage, 'getItem' | 'setItem'> = sessionStorage): void`, key `DocTypeRules.containersUnsupported`; a storage that throws still notifies;
  - `GroupRulesDocumentContext`, `GroupRulesBlockContext` (extend `UmbControllerBase`; consume the context, `onApply`, unregister on context change and in `destroy`, as `hide-probe.js` does); the notification is a `warning` through `UMB_NOTIFICATION_CONTEXT` with the localised text;
  - manifests `DocTypeRules.WorkspaceContext.GroupRules.Document` (`Umb.Workspace.Document`) and `.Block` (`Umb.Workspace.Block`), `api` the class.

- [ ] **Step 1: Failing tests.** `group-decisions`: the table above, plus a property with only `canHide: false` gives no decision. `containers-unsupported`: notifies once across two calls, again with a fresh storage. `group-rules.context` (Umbraco modules mocked as in `block-rules.context.test.ts`): `onApply` registered when the context arrives; a callback with rules calls `set('Groups', …)` and `removeContainers('Groups', …)` on that target; with `undefined` both with `[]`; unregisters on destroy. `manifests`: both aliases start with `DocTypeRules.`, and `typeof api === 'function'` with the class name (not a loader).
- [ ] **Step 2: Run** `npx vitest run src/groups`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: PASS; the two contexts are in `entry-point.js`, not in a chunk of their own.
- [ ] **Step 5: Commit** `feat: apply user group rules to pages and blocks`.

### Task 7: The user group picker

**Files:**
- Create: `Client/groups/user-groups.ts`, `user-group-options.ts`, `user-group-input.element.ts`; Tests: `user-groups.test.ts`, `user-group-options.test.ts`
- Modify: `Client/rules/rules.api.ts`, `rules.requests.ts`; Test: `rules.api.test.ts`; `Client/localization/en.ts`

**Interfaces:**
- Produces:
  - `rules.api.ts`: `type UserGroup = { alias: string; name: string }`, `type LoadUserGroupsSend = () => Promise<RulesApiResponse<UserGroupsResponseModel>>`, `loadUserGroups(send): Promise<UserGroup[] | undefined>` (never throws); `rules.requests.ts`: `createLoadUserGroups(host)`.
  - `user-groups.ts`: `class UserGroupsSource { constructor(load: () => Promise<UserGroup[] | undefined>); get(): Promise<UserGroup[] | undefined> }` that shares one request and does not keep a failure; `sharedUserGroups(host)` returns the one instance of the page.
  - `user-group-options.ts`: `userGroupOptions(groups: UserGroup[], value: string[]): Array<{ alias: string; label: string; selected: boolean; unknown: boolean }>`: every group in the server's order with its name, then each stored alias without a group (ignoring case) with the label `<alias> (unknown)`, selected; `toggleUserGroup(value: string[], alias: string, on: boolean): string[] | undefined` (keeps order, ignores case, `undefined` when empty).
  - `<doc-type-rules-user-group-input>`: properties `value: string[]` (default `[]`), `label: string`, `disabled: boolean`; fires `change` (read `value`, `[]` when nothing is selected). It renders one `<uui-checkbox>` per option with `data-mark="dtr-user-group:<alias>"`; while loading a `<uui-loader>`; when loading failed the stored aliases as checked options and the text of `userGroupsLoadFailed`. (My call: a checkbox list, not a dialog. A site has a handful of user groups, and it needs no modal.)
  - `en.ts`: `userGroupUnknown: '{0} (unknown)'`, `userGroupsLoadFailed: 'The user groups could not be loaded.'`.

- [ ] **Step 1: Failing tests**: `loadUserGroups` maps `items`, gives `undefined` on error and on a throw; `UserGroupsSource` sends one request for two callers and a new one after a failure; `userGroupOptions([{alias:'editor',name:'Editors'}], ['Editor','gone'])` → editor selected and not unknown, then `gone (unknown)` selected; `toggleUserGroup(['a'], 'b', true)` → `['a','b']`, `toggleUserGroup(['a'], 'A', false)` → `undefined`, toggling on an alias that is there changes nothing.
- [ ] **Step 2: Run** `npx vitest run src/groups src/rules/rules.api.test.ts`. Expected: FAIL.
- [ ] **Step 3: Implement** the functions, the source and the element.
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: user group picker for the rules views`.

### Task 8: The property control

**Files:**
- Create: `Client/groups/property-groups-editor.element.ts`
- Modify: `Client/groups/manifests.ts`, `manifests.test.ts`, `Client/localization/en.ts`

**Interfaces:**
- Consumes: `UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT` (`getProperty`, `setProperty(unique, alias, members)`), `observePropertyMandatory` with `UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT`, `<doc-type-rules-not-available>`, the picker of Task 7.
- Produces: manifest `{ type: 'docTypeRulesPropertyEditor', alias: 'DocTypeRules.PropertyEditor.UserGroups', weight: 200, element: () => import('./property-groups-editor.element.js') }`; element `doc-type-rules-property-groups-editor` with `propertyUnique`, `propertyAlias`. A `uui-box` with the headline "User groups" and two `umb-property-layout` rows: "Hide for user groups" (`data-mark="dtr-hide-for-groups"`, description the tidy text) and "Read-only for user groups" (`data-mark="dtr-read-only-for-groups"`). While the property is mandatory the hide picker is `disabled` and `<doc-type-rules-not-available>` shows under it; the stored list is kept, not cleared. It reads the section again after every write and when `propertyUnique` changes.
- `en.ts`: `userGroupsHeadline: 'User groups'`, `hideForGroups: 'Hide for user groups'`, `readOnlyForGroups: 'Read-only for user groups'`, `hideForGroupsDescription: 'Hiding tidies the screen. It does not protect the value.'`, `readOnlyForGroupsDescription: 'The property is shown and cannot be changed. This tidies the screen; it does not protect the value.'`.

- [ ] **Step 1: Failing manifest test**: the alias, the type and that the element is a loader.
- [ ] **Step 2: Implement** the element and manifest. Run `npm test` and `npm run build`. Expected: PASS. Its behaviour is tested in the browser (Task 10): Lit does not load in Vitest.
- [ ] **Step 3: Commit** `feat: user group rules in the property settings`.

### Task 9: The "Tabs and groups" control

**Files:**
- Create: `Client/groups/containers-list.ts`, `containers-editor.element.ts`; Test: `containers-list.test.ts`
- Modify: `Client/groups/manifests.ts`, `manifests.test.ts`, `Client/localization/en.ts`
- Modify: `E2E/tests/property-rules.spec.ts:306`, `E2E/tests/rules-save.spec.ts:275` (they assert that an element type has no Rules tab; from now on it has one with this control), and the test in `property-rules.spec.ts` that registers the probe's control for element types if it counts controls.

**Interfaces:**
- Consumes: `canHideContainer` (`rules/can-hide.ts`), `getContainer`, `setContainer(unique, members)`, `UMB_CONTENT_TYPE_WORKSPACE_CONTEXT`'s `structure.ownerContentType` and the workspace `unique` (the workspace is kept when another type opens: use the owner type only when its `unique` is the workspace's, as `owner-element-type.ts` does).
- Produces:
  - `containersList(contentType: { containers: Array<{ id: string; name?: string | null; type: 'Tab' | 'Group'; parent: { id: string } | null; sortOrder: number }>; properties: Array<{ container?: { id: string } | null; validation: { mandatory: boolean } }> }): Array<{ id: string; name: string; type: 'Tab' | 'Group'; depth: 0 | 1; canHide: boolean }>`: groups without a tab first, then each tab followed by its groups, each level by `sortOrder`; only the type's own containers (the owner content type holds no others); a group under a tab has depth 1.
  - manifest `{ type: 'docTypeRulesDocumentEditor', alias: 'DocTypeRules.DocumentEditor.Containers', weight: 50, meta: { forElementTypes: true }, element: () => import('./containers-editor.element.js') }`; element `doc-type-rules-containers-editor`. A `uui-box` "Tabs and groups", the tidy text once under the headline, one row per container (`data-mark="dtr-container:<id>"`, groups indented, an unnamed one shown as "(no name)") with the picker, disabled with `<doc-type-rules-not-available reason="docTypeRules_notAvailableMandatoryContainer">` when `canHide` is false. With no tabs or groups: the text of `containersNone`.
  - `en.ts`: `containersHeadline: 'Tabs and groups'`, `containersNone: 'This document type has no tabs or groups of its own.'`, `containerUnnamed: '(no name)'`, `notAvailableMandatoryContainer: 'Not available: it holds a mandatory property.'`.

- [ ] **Step 1: Failing tests** for `containersList`: order (root group, tab A, group in A, tab B), `sortOrder` within a level, `canHide` false for a tab whose group holds a mandatory property, depth, empty input; manifest test: alias, `meta.forElementTypes === true`.
- [ ] **Step 2: Run** `npx vitest run src/groups`. Expected: FAIL.
- [ ] **Step 3: Implement.** The control writes container rules only (never document rules: it is shown on element types).
- [ ] **Step 4: Update the two E2E assertions** to expect the Rules tab with this control on an element type.
- [ ] **Step 5: Run** `npm test` and `npm run build`. Expected: PASS.
- [ ] **Step 6: Commit** `feat: hide tabs and groups for user groups on the Rules tab`.

### Task 10: Browser tests

**Files:**
- Create: `E2E/tests/group-rules.spec.ts`
- Modify: `E2E/tests/helpers.ts`, `E2E/tests/leftovers.teardown.ts`

**Interfaces:**
- Consumes: everything above, on a running site with a fresh client build.
- Produces in `helpers.ts`:
  - `Backend.createUserGroup(purpose): Promise<{ id: string; alias: string; name: string }>`: `POST /umbraco/management/api/v1/user-group` with the sections Content and Settings, access to all languages, document root access and Umbraco's default document permissions; name starts with `DTR E2E`;
  - `Backend.createUser(purpose, groupId): Promise<{ id: string; email: string; password: string }>`: `POST /user`, then the administrator sets the password (`POST /user/{id}/change-password`); the password is generated per run and never logged. If Umbraco 17.9 refuses that for a user who never logged in, create the user with `IUserService` through a test-only endpoint in `test-sites/Website-V17` instead, and say so in the report;
  - `Backend.getLeftoverUsers()`, `getLeftoverUserGroups()`, and both in `cleanUp` (users before groups);
  - a `restricted` fixture: `{ page: Page; group: { alias: string } }`, a new browser context without storage state, logged in through the login screen as that user; closed after the test. The administrator's `page` is "the other user". The fixture keeps the administrator's renewed tokens handling of `test` untouched.
  - locators `hideForGroups(root)`, `readOnlyForGroups(root)`, `userGroupOption(root, alias)`, `containerRow(root, id)`.

- [ ] **Step 1: Write the tests** (each waits for the effective rules response, or something visible, before it asserts absence):
  1. property hidden for the restricted user, visible for the administrator;
  2. property read-only for the restricted user (its input is read-only or under Umbraco's overlay), editable for the administrator;
  3. tab hidden with its groups; group hidden; the tab of the same name contributed by a composition stays with the composition's property;
  4. the restricted user changes a visible field, saves and publishes; the hidden property's value and the read-only one are unchanged (read through the API);
  5. in a block, dialog and inline block list: a hidden property and a hidden group of the element type; the settings part too;
  6. first load without a flash: with `recordProperties`, the hidden property was never attached, on a page and in a block;
  7. a client validation message of a property is cleared when it becomes hidden, on a page and in a block: a text property with a validation pattern, an invalid value, then the probe's switch (`hide-probe.js`, `through: 'applier'`) hides and shows it again and the message is gone;
  8. a hidden tab that holds a property with a failing pattern: publishing reports the server's validation, and the test's console has no uncaught "Could not find the declared container" (the `test` fixture fails on uncaught package errors; add this text to what it fails on);
  9. document type editor: pick a group in both pickers of a property and on a tab, save with `saveWithRules`, reload, the choices are there; the tidy text shows;
  10. the hide picker is disabled with "Not available for a mandatory property." as soon as the mandatory switch is on, before a save; a stored hide rule on a mandatory property shows the warning "This rule is ignored: the property is mandatory." with its icon;
  11. an alias of a group that does not exist (put through the API) shows as "<alias> (unknown)" and as a warning; unticking it and saving removes both;
  12. a new, unsaved tab with a hide rule: after the first save the rule is stored under the tab's key and the restricted user does not see the tab (this decides the spec's open question; if it fails, add container keys to `RulesDraft.rekey` in this task, test first);
  13. an element type has the Rules tab with "Tabs and groups" and no document controls;
  14. a user with only the Settings section sees the user groups in the picker.
- [ ] **Step 2: Run.** Rebuild the client, restart the test site, then in `E2E`: `npx playwright test tests/group-rules.spec.ts`. Expected: PASS. A failure is a bug to fix in the task that owns the code, with a unit test first where one can catch it. If test 6 shows a flash because the guard rule is missed (Umbraco issue 21253), follow the groundwork spec: add the loading rule after the first structure emission.
- [ ] **Step 3: Run the whole suite** `npm run test:e2e`. Expected: PASS, no leftovers. For the known clean-up flake (a `DELETE document-type` or move that is never answered): restart the site, delete the `DTR E2E` items through the API, run once more, and report it.
- [ ] **Step 4: Commit** `test: browser tests for hide and read-only per user group`.

### Task 11: Package check, docs, final verification

**Files:**
- Modify: `.github/scripts/check-package.ps1`, `.github/scripts/tests/check-package.tests.ps1` (the new lazy chunks: `property-groups-editor.element-????????.js`, `containers-editor.element-????????.js`, and any shared chunk the build makes for the picker; no new assembly), `README.md`, `docs/extending.md`, `CONTRIBUTING.md`, `CLAUDE.md`, the spec's status line ("built").

- [ ] **Step 1: README.** A section "Hide and read-only per user group" before "Known limits": the tidy-screen statement first ("This tidies the screen. It is not access control: …"), what can be set and where, the behaviour list of the spec, then its limits. Move the rule out of "Planned rules". Under "Credits", an "Inspiration" entry for Umbraco.Community.AdminOnly and Umbraco.Community.PropertyVisibility (no code copied).
- [ ] **Step 2: `docs/extending.md`.** The members `hideForGroups`, `readOnlyForGroups` (stored) and `hidden`, `readOnly` (effective) with the not-access-control line; `GET /user-groups` in the routes table; the warnings section (the package now has rules that warn; codes `unknownUserGroup`, `hideIgnoredMandatory`); "Controls for element types" (the package now has one, so every element type has a Rules tab); `removeContainers` under "The applier"; the intro sentence that lists the shipped rules.
- [ ] **Step 3: `CONTRIBUTING.md` and `CLAUDE.md`.** Known limits of the spec; the E2E helpers (users, groups, the `restricted` fixture). `CLAUDE.md`: status paragraph, `Groups` folders and `src/groups` under "Where things are", `tests/group-rules.spec.ts`, and under "Things that bite" what this build found (at least: `removeContainer` marks the type as edited and throws while the type is not in the structure; the `/containers.` uniques; the rejection listener; warning providers are synchronous and block on the user group service). Add lines; do not reorder.
- [ ] **Step 4: Verify everything, fresh.**
  - `dotnet build src` → 0 warnings, 0 errors.
  - `dotnet test src` → all pass (SQL Server persistence cases skipped without `DTR_SQLSERVER_CONNECTION`; say so).
  - client: `npm ci && npm test && npm run build`.
  - `dotnet pack src -c Release --output artifacts/nuget`, `pwsh .github/scripts/check-package.ps1 -PackageDirectory artifacts/nuget`, `pwsh .github/scripts/tests/check-package.tests.ps1`.
  - `pwsh scripts/check-pending-model-changes.ps1` → no pending changes (the rules are JSON; no migration).
  - restart the site, `npm run test:e2e` (all specs, `block-guard.spec.ts` included).
- [ ] **Step 5: Commit** `docs: hide and read-only per user group`.
- [ ] **Step 6: Whole-branch review** with superpowers:requesting-code-review against the spec and this plan; fix what it finds, test first; run Step 4 again; commit. Then report to the product owner with the real results. No push.

## Not in this plan

- A property with a conditional mandatory rule cannot be hidden: spec 8 extends `HideEligibility` and `canHide` when its rule exists.
- Cleaning up aliases when a user group is deleted: the spec keeps the alias and shows the warning.
