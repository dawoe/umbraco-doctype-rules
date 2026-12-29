# Extending Doctype Rules

This page describes how to add a rule: a control on a Rules tab, the data it stores, and the code that applies it in the content editor. It is for features inside this package and for other packages.

The package ships six rules: Prevent unpublish and Prevent delete, Hide preview button and Hide links, creation restrictions, hide and read-only per user group, conditional display, and conditional mandatory (see the README: [protection](../README.md#prevent-unpublish-and-prevent-delete), [hiding](../README.md#hide-preview-button-and-hide-links), [creation](../README.md#creation-restrictions), [user groups](../README.md#hide-and-read-only-per-user-group), [conditional display](../README.md#conditional-display), [conditional mandatory](../README.md#conditional-mandatory)). Their settings are on the Rules tabs of a document type and of its properties. A complete working example is `marker.js` in [`test-sites/Website-V17/App_Plugins/DocTypeRulesE2E`](../test-sites/Website-V17/App_Plugins/DocTypeRulesE2E): plain JavaScript, a control on each tab and a consumer of the effective rules. It exists for the E2E tests and is not part of the package. The two probes next to it use internal parts of the package; do not copy them to another package.

## What you can rely on

The package has not had a stable release, so all of this can still change before the first one.

Meant for other packages:

- The extension types `docTypeRulesDocumentEditor` and `docTypeRulesPropertyEditor`, what their elements receive, and `meta.forElementTypes` of the first.
- The context alias `DocTypeRules.WorkspaceContext` with `ready`, `loadFailed`, `document`, `changed`, `getDocument`, `setDocument`, `getProperty`, `setProperty`, `getContainer` and `setContainer`.
- The context alias `DocTypeRules.EffectiveRulesContext` with `rules`, `loadFailed`, `onApply` and `forContentType`. An `onApply` callback may rely on its first argument only.
- The shape of the effective rules ([below](#read-the-rules-in-the-content-editor)), including `canHide`.
- The shape of the stored rules (below), including the members of the package's own rules:
  - `preventUnpublish`, `preventDelete`, `hidePreview` and `hideLinks` in the `document` section: booleans. `false` is the same as absent and is not written. They are read and written like any other member, in the contexts and in the API. Do not use these names for your own members. `hidePreview` and `hideLinks` only change what the content editor shows; the server does not act on them.
  - `creation` in the `document` section: how often a page of the type may exist. It is absent without a restriction. Otherwise it is `{ "mode": "onceInCms" | "onceUnderParent" | "onceUnderAncestor", "boundaryTypes": ["<document type key>"] }`. `mode` is required. `boundaryTypes` is there with `onceUnderAncestor` only, and needs at least one key of an existing document type that is not an element type; duplicates are dropped. With another mode, a list with keys is rejected and an empty list is accepted and dropped. Unlike the rest of the rules, members you add inside `creation` are not kept.
  - `hideForGroups` and `readOnlyForGroups` in a property section and `hideForGroups` in a container section: lists of user group aliases, absent when empty. An alias is not empty, at most 255 characters and without white space at its start or end, or the save is rejected. Duplicates are dropped, ignoring case. An alias without a user group is accepted and gives a warning. These rules are a tidy-screen feature, not access control: the server does not enforce them.
  - `showWhen` in a property section: when the property is shown. It is absent without a rule. Otherwise it is a list with exactly one condition, `[{ "trigger": "<property type key>", "comparison": "...", "value": "..." }]`; see [The condition of `showWhen` and `mandatoryWhen`](#the-condition-of-showwhen-and-mandatorywhen). By itself it only changes what the content editor shows: it is not access control, and the server refuses nothing because of it. The server does take it into account for `mandatoryWhen` on the same property, which counts only while the property is shown.
  - `mandatoryWhen` in a property section: when the property is mandatory. It has the same shape as `showWhen` and is absent without a rule. Unlike `showWhen`, the server enforces it: a page is not published while the condition holds and the property is empty.
  - The names `canHide`, `hidden`, `readOnly`, `hideForGroups`, `readOnlyForGroups`, `showWhen` and `mandatoryWhen` are reserved for the package in the property and container sections. `canHide`, `hidden` and `readOnly`, in any casing, are dropped when the rules are saved and ignored when they are in the database.
- The Management API routes (below).

Internal, and changed without notice:

- All C# types, including `IDocTypeRulesService`, the rules classes and the controllers. There is no supported C# API.
- The database table and its EF Core model.
- Every other member of the two contexts, the other manifest aliases, the client classes and the generated client. This includes what the protection rules use to hide menu actions: the condition `DocTypeRules.Condition.DocumentNotProtected` and the global context `DocTypeRules.GlobalContext.ProtectionRules` with its context alias `DocTypeRules.ProtectionRulesContext`. It also includes the condition `DocTypeRules.Condition.NotHiddenByRules` of the hide rules, and the content type filter and notification handlers of the creation restrictions. For conditional display and conditional mandatory it includes the evaluators, the condition check, the features with their contexts, and the texts of their warnings and refusals; for conditional mandatory also the check around Umbraco's property validation, the validator in the browser and the type of its messages (`DocTypeRules.MandatoryWhen`).
- Everything the package's own property rules are built on, described under [Rules on properties and blocks](#rules-on-properties-and-blocks): the second argument of an `onApply` callback (the target, with its applier), the block rules context `DocTypeRules.BlockRulesContext`, the hold on the properties of a block, the contributors, the warning providers, the key references and the element `doc-type-rules-not-available`.

The package ships no TypeScript declaration files. A TypeScript consumer declares the types it needs itself and creates a context token from the alias, for example `new UmbContextToken('DocTypeRules.WorkspaceContext')`. In plain JavaScript you pass the alias string to `consumeContext`.

## Add a control to a Rules tab

There are two Rules tabs, and each has its own extension type:

| Tab | Extension type | The control gets |
|---|---|---|
| On a document type | `docTypeRulesDocumentEditor` | No properties. |
| In the settings of a document type's property | `docTypeRulesPropertyEditor` | `propertyUnique` and `propertyAlias`, as properties and as attributes (HTML lowercases the attribute names). |

Every registered control of a type is shown, ordered by `weight`; on an element type, only the document controls that ask for it ([below](#controls-for-element-types)). The package registers its own user group controls here. A control has no save button: the document type's Save button stores the rules.

Register the controls in your package's `App_Plugins/MyPackage/umbraco-package.json`:

```json
{
    "name": "My package",
    "version": "1.0.0",
    "extensions": [
        {
            "type": "docTypeRulesDocumentEditor",
            "alias": "MyPackage.RulesEditor.Document",
            "name": "My Package Document Rule",
            "weight": 100,
            "js": "/App_Plugins/MyPackage/document-rule.js",
            "elementName": "my-package-document-rule"
        },
        {
            "type": "docTypeRulesPropertyEditor",
            "alias": "MyPackage.RulesEditor.Property",
            "name": "My Package Property Rule",
            "weight": 100,
            "js": "/App_Plugins/MyPackage/property-rule.js",
            "elementName": "my-package-property-rule"
        }
    ]
}
```

A bundle built with Vite can register the same manifests from its entry point, with `element: () => import('./document-rule.element.js')` instead of `js` and `elementName`. Inside this package, add them to `src/rules/manifests.ts`; a manifest alias then starts with `DocTypeRules.`.

### The document control

`App_Plugins/MyPackage/document-rule.js`:

```js
import { UmbElementMixin } from '@umbraco-cms/backoffice/element-api';

class DocumentRuleElement extends UmbElementMixin(HTMLElement) {
    #rules;
    #input = document.createElement('input');

    constructor() {
        super();

        this.#input.type = 'checkbox';
        const label = document.createElement('label');
        label.append(this.#input, ' Highlight pages of this type');
        this.attachShadow({ mode: 'open' }).append(label);

        this.#input.addEventListener('change', () => {
            // `undefined` removes the member.
            this.#rules?.setDocument({ myPackageHighlight: this.#input.checked || undefined });
        });

        this.consumeContext('DocTypeRules.WorkspaceContext', (rules) => {
            this.#rules = rules;
            // Observe: the rules can change while the control is shown.
            this.observe(
                rules?.document,
                (section) => (this.#input.checked = !!section?.myPackageHighlight),
                'observeDocument',
            );
        });
    }
}

customElements.define('my-package-document-rule', DocumentRuleElement);
```

### The property control

`App_Plugins/MyPackage/property-rule.js`:

```js
import { UmbElementMixin } from '@umbraco-cms/backoffice/element-api';

class PropertyRuleElement extends UmbElementMixin(HTMLElement) {
    #rules;
    #unique;
    #input = document.createElement('input');

    propertyAlias = '';

    constructor() {
        super();

        this.#input.type = 'checkbox';
        const label = document.createElement('label');
        label.append(this.#input, ' Highlight this property');
        this.attachShadow({ mode: 'open' }).append(label);

        this.#input.addEventListener('change', () => {
            if (this.#unique) {
                this.#rules?.setProperty(this.#unique, this.propertyAlias, {
                    myPackageHighlight: this.#input.checked || undefined,
                });
            }
        });

        this.consumeContext('DocTypeRules.WorkspaceContext', (rules) => {
            this.#rules = rules;
            this.#read();
        });
    }

    get propertyUnique() {
        return this.#unique;
    }

    set propertyUnique(unique) {
        this.#unique = unique;
        this.#read();
    }

    #read() {
        if (this.#rules && this.#unique) {
            this.#input.checked = !!this.#rules.getProperty(this.#unique).myPackageHighlight;
        }
    }
}

customElements.define('my-package-property-rule', PropertyRuleElement);
```

### The element contract

Reading and writing:

- Read and write through the rules context. Keep no copy of the rules in the control.
- The setters merge the members you pass into the section. A member set to `undefined` is removed, and a property or container section without members is removed. The getters return copies, `{}` when there are no rules.
- All features share a section, so give your members names that cannot collide, for example with your package name as a prefix.
- The document rules have the observable `document`. There is no observable per property or container: read when the control gets its values, and again after writing. A control that depends on what another control stores observes `changed` and then reads again with the getters. `changed` emits when you subscribe, after every edit and after the rules were loaded or saved; the number it gives has no meaning. The package's own user group controls use it to follow a "mandatory when" rule.
- A property that is not saved yet has a temporary key and may have an empty alias. Pass both to `setProperty`; the rules follow the property to its final key.
- Closing the property settings without Submit discards what was changed there. You do nothing for this.

When the rules can be edited:

- **Controls must be rendered only when the rules context is `ready`.** The two Rules tabs do this for registered controls. Until the stored rules are loaded, and after loading failed, the setters change nothing and log a warning, because saving would otherwise replace the stored rules. Code that uses the context outside these tabs must observe `ready` itself.

Where the tabs appear:

- The tabs exist for document types, not for media or member types.
- An element type has no document rules. The property tab is there for element types too, and so is the document tab: the package registers a control for element types.

### Controls for element types

A `docTypeRulesDocumentEditor` manifest can have `"meta": { "forElementTypes": true }`. The control is then shown on the Rules tab of element types too. The package has one such control, **Tabs and groups**, so every element type has a Rules tab.

- Every element type gets the tab, with only the controls that have the member. A registered control counts also when its own conditions hide it; the tab then says that there are no rules.
- Such a control must not write document rules on an element type. They are cleared before the rules are saved, and the API rejects them. Write container or property rules.
- A document type that is turned into an element type while it is open keeps its tab. It then shows the controls for element types; the package's own is one of them.

### Warnings

The server can return warnings with the rules: something is accepted but probably not intended. The package shows them as a list above the controls: a warning about a property on the Rules tab of that property, every other one (about the document type, or about a tab or group) on the Rules tab of the document type. They are replaced after every save of the document type: by those in the answer when the rules are saved with it, and otherwise by those of a new `GET`. That `GET` leaves the edited rules alone. The rules per user group give three: `unknownUserGroup` (a rule names a group that does not exist), `hideIgnoredMandatory` (a hide rule on a mandatory property, or on a tab or group that holds one) and `hideIgnoredMandatoryWhen` (the same for a property with a `mandatoryWhen`). Conditional display gives warnings, when it ignores a stored rule: `showWhen.mandatory`, `showWhen.triggerMissing`, `showWhen.comparison`, `showWhen.variation` and `showWhen.invalid`. Conditional mandatory gives the same five, with `mandatoryWhen` in place of `showWhen`. Another package cannot add warnings.

### Containers

`getContainer` and `setContainer` work like the property methods, for the rules of a tab or group. The package has no extension point for a control on a tab or group yet. Its own settings for tabs and groups are one document control that lists them.

## How the rules are stored

One JSON document per document type, in the table `docTypeRules`:

```json
{
    "schemaVersion": 1,
    "document": {},
    "properties": { "<property type key>": {} },
    "containers": { "<tab or group key>": {} }
}
```

- `document` holds the rules of the document type itself.
- Property and container rules are keyed by key, never by alias or name. A document type is identified by its key too.
- A rule that names user groups stores their aliases.
- Property rules are stored on the type that owns the property. A composition's property rules therefore apply to every type that uses it. The same goes for the rules of its tabs and groups. The `document` section of a composition does not apply.
- Members the package does not know are preserved end to end: the client, the API and the database keep them, so your members need no server code to be stored.
- A set without any data is not stored: the record is deleted.
- Rules of a removed property, tab or group are removed when the document type is saved. Deleting a document type removes its record. It also removes the type from the `boundaryTypes` of other types' creation restrictions; a restriction left without boundary types is removed, with a warning in the log. When the trigger of a `showWhen` or a `mandatoryWhen` is removed, that rule is removed too, also on the types that use the saved type as a composition, with a warning in the log. Making a type an element type removes its document rules.

### The condition of `showWhen` and `mandatoryWhen`

| Member | What it is |
|---|---|
| `trigger` | Required. The key of the property type whose value is compared. It is another property of the document type or of one of its compositions. |
| `comparison` | Required. `equals`, `notEquals`, `contains`, `notContains`, `isEmpty` or `isNotEmpty`. |
| `value` | A string. Required for the first four, and not allowed for `isEmpty` and `isNotEmpty`: leave it out, an empty string is refused too. |

The property editor of the trigger decides its kind, and the kind decides the comparisons:

| Kind | Schema alias of the property editor | Comparisons |
|---|---|---|
| `boolean` | `Umbraco.TrueFalse` | `equals`, with the value `"true"` (on) or `"false"` (off) |
| `text` | `Umbraco.TextBox`, `Umbraco.TextArea`, `Umbraco.RadioButtonList`, `Umbraco.EmailAddress` | `equals`, `notEquals`, `isEmpty`, `isNotEmpty` |
| `number` | `Umbraco.Integer`, `Umbraco.Decimal` | the same; the value is a number with a point as decimal separator |
| `list` | `Umbraco.DropDown.Flexible`, `Umbraco.CheckBoxList`, `Umbraco.Tags` | `contains`, `notContains`, `isEmpty`, `isNotEmpty`; the value is one option |
| `other` | every other one | `isEmpty`, `isNotEmpty` |

The kind is not stored: a data type can change. Unlike the rest of a property section, members you add inside a condition are not kept. A `PUT` is refused when the condition does not fit the document type, when there is more than one, or when the conditions of `showWhen` form a circle. Those of `mandatoryWhen` may: a mandatory property hides nothing.

## Read the rules in the content editor

The context `DocTypeRules.EffectiveRulesContext` on the document workspace holds the effective rules of the open document's type: its own rules plus the property and container rules of its compositions. If both have rules for the same key, the type's own win. The context applies no rule itself. It does keep all properties away while the rules load, for at most 3 seconds, so that a property that a rule hides does not show first.

| Member | What it is |
|---|---|
| `rules` | Observable: `{ documentTypeKey, document, properties, containers }`, or `undefined` while the rules load, after loading failed and without a document. |
| `loadFailed` | Observable: whether loading failed. |
| `onApply(callback)` | Runs `callback(rules)` after every change of the open document or its type and after the rules loaded, and at once when registering while there are rules. It does not run again when loading fails. Returns what unregisters it. |
| `forContentType(key)` | A promise of the rules of any document type, such as the element type of a block; `undefined` when loading failed. |

The effective rules are not a copy of the stored ones:

- A property that is mandatory in Umbraco has `canHide: false`: a rule must not hide it, because Umbraco does not publish a page while it is empty. The member is absent otherwise, also for a property with a `mandatoryWhen`. So a property without any rules can have an entry in `properties`.
- The rules are resolved for the current user. A property can have `hidden: true` and `readOnly: true`, a container `hidden: true`; the members are absent otherwise. The lists of user groups are not sent. A property with `canHide: false` is never `hidden`, and neither is a container that holds one. These say what the editor shows. They are not access control.
- `showWhen` is resolved: `[{ triggerAlias, kind, comparison, value?, variesByCulture?, triggerVariesByCulture? }]`. It has the alias of the trigger instead of its key, and its kind. `variesByCulture` says that the property itself has a value per language on this document type, `triggerVariesByCulture` that the trigger has; both are absent when false. The member is absent when the stored rule cannot be used, for example on a mandatory property. The property is then shown.
- `mandatoryWhen` is resolved the same way, to the same shape. It is absent when the stored rule cannot be used, for example on a property that is mandatory in Umbraco. The property is mandatory while this condition holds and, when it has a `showWhen` too, that one holds as well.
- **Hiding a property does not make it optional.** The server knows `showWhen` and nothing else that hides. When a feature of your package hides a property that has a `mandatoryWhen`, the server still refuses the publish while it is empty, and the editor does not see the field. Do not hide a property that has this member.
- Members of your own are passed on unchanged.

Use `onApply` for anything you add to the workspace, such as guard rules: the workspace drops those when it opens another document. The callback is synchronous.

**`onApply` is called with `undefined` several times when the editor switches documents, so the callback must be idempotent:** first remove what the previous call added, then add nothing for `undefined`.

The callback can run before the workspace has the data of the document: the rules are requested as soon as Umbraco knows its type. Observe the values you need instead of reading them once.

Callbacks run before the properties appear, but only those that are registered when the rules arrive. A context that is loaded from a file, like the one below, can be later. When that matters, register the context from an entry point with `api` set to the class itself instead of a path or an import.

A consumer is a workspace context of its own. In `umbraco-package.json`:

```json
{
    "type": "workspaceContext",
    "alias": "MyPackage.WorkspaceContext.ApplyRules",
    "name": "My Package Apply Rules",
    "api": "/App_Plugins/MyPackage/apply-rules.js",
    "conditions": [{ "alias": "Umb.Condition.WorkspaceAlias", "match": "Umb.Workspace.Document" }]
}
```

`App_Plugins/MyPackage/apply-rules.js`:

```js
import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';

class ApplyRules extends UmbControllerBase {
    #unregister;
    highlighted = [];

    constructor(host) {
        super(host);

        this.consumeContext('DocTypeRules.EffectiveRulesContext', (context) => {
            this.#unregister?.();
            this.#unregister = context?.onApply((rules) => this.#apply(rules));
        });
    }

    #apply(rules) {
        // Replace what the previous call did; `rules` is undefined while there are none.
        this.highlighted = Object.entries(rules?.properties ?? {})
            .filter(([, section]) => section.myPackageHighlight)
            .map(([propertyTypeKey]) => propertyTypeKey);
    }

    destroy() {
        this.#unregister?.();
        super.destroy();
    }
}

export { ApplyRules as api };
```

The editor loads the rules of a document type once while it stays open. See [Known limits](../CONTRIBUTING.md#known-limits).

## The server side

`IDocTypeRulesService` (get, save, effective rules) is internal for now, so another package cannot call it, add validation or enforce a rule on the server through C#. It can use the Management API, under `/umbraco/doctyperules/api/v1`, as a signed-in backoffice user:

| Request | Operation id | Needs access to | Answers |
|---|---|---|---|
| `GET /document-type/{key}` | `getRules` | Settings section | `{ rules, warnings }`; 404 for an unknown document type. A warning is `{ code, message, propertyKey, containerKey }`; a key is `null` or absent when the warning is not about one. |
| `PUT /document-type/{key}` with `{ rules }` | `updateRules` | Settings section | The stored `{ rules, warnings }`; 400 when the rules do not fit the document type, 404 for an unknown one. |
| `GET /effective?key=...&key=...` | `getEffectiveRules` | Content section | `{ items }`, one per known document type, in the shape of `rules` above. At most 40 keys per request. |
| `GET /protected-types` | `getProtectedTypes` | Content section | `{ preventUnpublish, preventDelete }`: the keys of the document types that have each rule. |
| `GET /user-groups` | `getUserGroups` | Settings section | `{ items: [{ alias, name }] }`: every user group, ordered by name. It needs no access to the Users section. |

The protection rules refuse in Umbraco's notifications, so your code gets the same refusal when it unpublishes or deletes through Umbraco's services:

- `IContentService` returns a result that says the operation was cancelled, with a message of the category `Doctype Rules`.
- `IContentTypeService` gives no message when it refuses to delete a document type. `Delete` returns nothing, and `DeleteAsync` returns only a status: cancelled by a notification, or on Umbraco 17.0.0 success. The message is in Umbraco's event messages. Check whether the document type still exists.

The creation restrictions refuse in two places. Umbraco runs content type filters for the create dialog, and when its content editing service validates the parent of a create, copy, move or restore; the answer there is Umbraco's own, without a message of the package. Code that calls `IContentService` is refused in Umbraco's notifications: `Save` and `Move` return a result that says the operation was cancelled, with a message of the category `Doctype Rules`; `Copy` returns `null` and the message is in Umbraco's event messages. One refused page cancels a whole `Save` of several pages.

Conditional mandatory refuses in Umbraco's property validation, so your code gets Umbraco's own answer for an invalid page. `IContentService.Publish` returns `FailedPublishContentInvalid` with the properties in `InvalidProperties`. The publish request of Umbraco's Management API answers 400 "Invalid document" with their aliases in `invalidProperties`. For a field in a block both name the property that holds the blocks. Umbraco's validation request for a page (`/document/{id}/validate`) reports the fields in blocks, but not the page's own properties: those are only refused at the publish.

The message texts can change.

`PUT` replaces the whole set. It is rejected when a property or container key does not belong to the document type itself, when an element type gets document rules, or when a `showWhen` or `mandatoryWhen` does not fit the document type, also one that did when it was stored. Either of them on a mandatory property is accepted, with a warning, and ignored.

## Add a rule inside this package

A feature that ships with the package adds typed members and server code. The save path stays as it is.

1. **Fields.** Add the members to `DocumentRules`, `PropertyRules` or `ContainerRules` in `*.Core/Rules`. Include each one in that class's `IsEmpty`, or a set that holds only this member is deleted instead of saved. A member of `PropertyRules` or `ContainerRules` does not reach the content editor by itself: the effective rules have their own classes, and only members the package does not know are copied to them. See the contributor in step 3.
2. **API.** Add the same members to the matching model in `*.BackOffice/Models` and to `RuleModelMapper`, in both directions; a typed member that is missing there is lost. A `bool` that is left out when `false` gets `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]` on both classes; for the models listed in `OptionalRulesDocumentFilter` (`ConfigureSwaggerOptions`) this also makes it optional in the OpenAPI document, so a new section model belongs in that list. Assert it in an API test, as `RulesApiTests` does for `hidden` and `readOnly`, `ShowWhenApiTests` for `showWhen` and `MandatoryWhenApiTests` for `mandatoryWhen`. Then [regenerate the client](../CONTRIBUTING.md#management-api). No database migration is needed, the rules are JSON.
3. **Server logic.** Validation goes in `DocTypeRulesService.Validate`. Clean-up of references the rule holds goes in `ContentTypeSavedHandler`. The service has two extension points. Both are internal, and both are registered as singletons, for example `builder.Services.AddSingleton<IRuleWarningProvider, MyProvider>()`:
   The rules per user group, conditional display and conditional mandatory use both and are the examples: `GroupRulesContributor` and `GroupRulesWarningProvider` in `*.Infrastructure/Groups`, `ShowWhenContributor` and `ShowWhenWarningProvider` in `*.Infrastructure/Conditions`, `MandatoryWhenContributor` and `MandatoryWhenWarningProvider` in `*.Infrastructure/Mandatory`. The last two contributors resolve the conditions and leave out what cannot be used; their warning providers warn about what they leave out. Both interfaces are synchronous.

   - `IEffectiveRulesContributor` turns stored property and container rules into what the content editor gets. Add the member it needs to `EffectivePropertyRules` or `EffectiveContainerRules`, to the matching API model and to `RuleModelMapper`, and fill it in `Apply`, also when it is a plain copy of the stored member. The context gives the document type, the user's group aliases and the stored sections of the type and its compositions. Contributors run in registration order, after `canHide` is set. Change only `Properties` and `Containers` of the effective rules: the sections in the context and `effective.Document` are the stored ones, which the document types of one request share. A contributor that throws fails the request, and the editor then shows every property.
   - `IRuleWarningProvider` gives warnings about a stored set. Set `PropertyKey` or `ContainerKey` when the warning is about one. A provider that throws is logged and all its warnings are left out; the save still succeeds. A `PUT` asks every provider twice, so keep it cheap.
4. **Editor control.** Register an extension as above, with its texts in `src/localization/en.ts`. A lazy-loaded chunk that the package needs belongs in `.github/scripts/check-package.ps1` and its test.
5. **Enforcement.** In the editor, use `onApply` of the effective rules context; for a rule that hides a property or makes it read-only, see [Rules on properties and blocks](#rules-on-properties-and-blocks). On the server, handle Umbraco's notifications and read the rules through `IDocTypeRulesService`, or through `IDocTypeRulesStore` when you need every document type that has the rule. A rule that restricts what may happen needs both. A rule that only changes what the editor shows can instead put a condition on one of Umbraco's extensions and read `rules` and `loadFailed` of the effective rules context, as the hide rules do in `src/display`. The protection rules are the example: `Protection` in `*.Core` and `*.Infrastructure`, and `src/protection` in the client, which also covers menus outside the document workspace. A rule about what a page must hold before it is published belongs in Umbraco's property validation, which every way to publish goes through: see `ConditionalMandatoryValidationService` in `*.Infrastructure/Mandatory`, and `src/mandatory-when` for the client. A rule about which document types may be created is an `IContentTypeFilter`, as `Creation` in `*.Infrastructure` is; its control is in `src/creation`.
6. **Tests.** Write them first: unit tests for server and client, integration tests, and an E2E test for what the editor sees.

### Conditions

Conditional display and conditional mandatory share these parts. All of them are internal; only the stored and the effective shape of `showWhen` and `mandatoryWhen` are public contract.

| Part | Where | Again for another rule |
|---|---|---|
| `RuleCondition`, `ConditionComparison` and `RuleConditionModel` | `*.Core/Rules`, `*.BackOffice/Models` | Yes, the stored condition. |
| `TriggerKinds`: the kind of a property editor and its comparisons | `*.Core/Conditions` | Yes. |
| `ConditionCheck`: can this condition be used on this property | `*.Core/Conditions` | Yes. `Message` takes the name of the rule, and the condition itself because some messages name its comparison or value. |
| `ConditionEvaluator`: does the condition hold for a value | `*.Core/Conditions` | Yes, for a check on the server. Conditional display itself evaluates only in the browser. |
| `ConditionResolver`: turns the stored conditions of a property into effective ones, or into nothing when one of them cannot be used | `*.Core/Conditions` | Yes, in the contributor. |
| `ConditionWarnings`: says why the conditions cannot be used | `*.Core/Conditions` | Yes, in the warning provider. It does not look at whether the property is mandatory; each provider does that itself, because the reason differs. |
| `trigger-kinds.ts` and `condition-evaluator.ts`, the client's copies | `src/conditions` | Yes. |
| `EffectiveCondition`: a condition with the alias and kind of its trigger | `*.Core/Conditions` | Yes. |
| `ConditionalMandatory` and `mandatory.ts`: is the property mandatory now, "show only when" included | `*.Core/Conditions`, `src/conditions` | Yes, when another rule must know it. |
| `condition-editor.element.ts` and `condition-control.ts`: the box with the property, the comparison and the value | `src/conditions` | Yes. A subclass gives the member, the marks for tests and the texts. |
| `ShowWhenCycles`, `ShowWhenContributor`, `ShowWhenWarningProvider` | `*.Core/Conditions`, `*.Infrastructure/Conditions` | No, they are about `showWhen`. |
| The features | `src/show-when`, `src/mandatory-when` | As examples. |

- **There are two evaluators, and one table of cases that both run:** `src/test/condition-cases.json`, with each value as the browser holds it and as the server stores it. A change starts with a case there. The differences that no case pins are in the header of `condition-evaluator.ts` and in [Known limits](../CONTRIBUTING.md#known-limits).
- **"Mandatory now" has a table of its own:** `src/test/mandatory-cases.json`, for `ConditionalMandatory` and `mandatory.ts`. It covers the two rules on one property and the languages. A change to that decision starts with a case there, a change to a comparison with one in `condition-cases.json`.
- **The server resolves and filters, the client applies what it gets.** The contributor looks up the alias and the kind of the trigger and leaves a condition out when it cannot be used. So the first decision in the browser needs only the values, and nothing flashes. Put a new reason to ignore a rule in `ConditionCheck`, so that the contributor and the warning agree.
- The types in `trigger-kinds.ts` are written by hand. A test compares them with the generated ones; `tsc` in `npm run build` checks it, `npm test` does not.

### Rules on properties and blocks

All of this is internal. The code is in `src/effective` and `src/rules` of the client.

**Two contexts, one callback.** `UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT` is there for a page, `UMB_DOCTYPE_BLOCK_RULES_CONTEXT` for a block, in a dialog or inline. Both have `onApply`, and both call back with `(rules, target)`. The block context calls back for the content part and for the settings part, each with the rules of its own element type. A block outside a page (in a media item, a member or a blueprint) gets no rules.

| `target` | What it is |
|---|---|
| `part` | `document`, `content` or `settings`. |
| `applier` | Puts decisions on Umbraco's property guards. |
| `getValue(alias, culture)`, `observeValue(alias, culture)` | The value of a property on the page or in this part of the block; without a culture the invariant one. Values of a segment are not looked at. |
| `structure` | Umbraco's content type structure, for example to find a property's key by its alias. |
| `validation` | Umbraco's validation context, `undefined` until Umbraco provided it. |

Keep state per target, not per context.

**The applier.** `target.applier.set(feature, decisions)` replaces all decisions of the feature. A decision is `{ propertyKey, culture?, view?: false, write?: false }`: `view: false` hides the property and `write: false` makes it read-only. A decision without a culture is for all languages.

```ts
context.onApply((rules, target) => {
  target.applier.set('MyFeature', rules ? decisionsFrom(rules) : []);
});
```

- Answer `undefined` rules with `set(feature, [])`. The applier knows `canHide` from the rules, so decisions given without rules are not checked against it.
- It only denies. Umbraco's own permissions and the other features keep working, and a property shows only when nobody denies it.
- It ignores `view: false` for a property with `canHide: false`; `write: false` still applies.
- Call `set` again in every callback. Umbraco clears the guards when another page opens, and the applier keeps no list.
- A feature name is not empty, has no dot or `/` and is not `Loading`; otherwise `set` and `removeContainers` throw. The feature owns every guard rule whose unique starts with `DocTypeRules.<feature>.`: the applier removes those it does not know.
- When a property becomes hidden, its validation messages from the browser and from the server are removed, also those below its value (the blocks in it). Nobody can solve a message of a field that is gone, and Umbraco submits no block dialog with a message in it. On a page the server repeats its message at the next publish. Messages of another type stay: they belong to whoever added them.
- `useRules`, `hold`, `release` and `destroy` are for the two contexts. Do not use `propertyViewGuard` and `propertyWriteGuard` of the target in a feature.

**Tabs and groups.** `target.applier.removeContainers(feature, containerKeys, { onUnsupported })` replaces the tabs and groups the feature takes out of the editor. Call it in every callback, with `[]` for `undefined` rules.

- Their properties, and those of the groups in a tab, are hidden at once. They stay hidden when the removal fails.
- A tab or group is removed once the structure has loaded, and again when the structure brings it back. It uses `structure.removeContainer` with `preventRemovingProperties`, which is not a documented extension point of Umbraco.
- One that holds a property with `canHide: false` stays.
- With `[]` the properties are no longer hidden. What was removed comes back only when Umbraco loads the structure again.
- `onUnsupported` runs at most once per call, when this Umbraco version cannot remove a tab or group. A removal that throws is logged and tried again at the next change of the structure.

`src/groups` in the client is the example: it gives both `set` and `removeContainers` its decisions.

**Register the feature's contexts with the class itself**, `api: MyFeatureContext` and not `api: () => import(...)`, one for `Umb.Workspace.Document` and one for `Umb.Workspace.Block`. The properties wait for the rules, not for a feature: one that registers `onApply` after the rules arrived makes its properties flash. `hide-probe.js` in the test site is a small feature that does all of this. `src/show-when` is another one the package ships: `ShowWhenFeature` has the logic without Umbraco, `show-when.context.ts` the two contexts. It makes its first decision inside the `onApply` callback, before it returns, and then follows the values of the triggers. `src/mandatory-when` is built the same way and is the example for a feature that works on validation instead of the guards: it does not use the applier. The target does not tell which languages there are, so the contexts read them from Umbraco's document and block workspace.

**The hold on a block.** Umbraco's property list of a block can hold a property twice, and a deny rule then removes only one. `BlockPropertyListHold` prevents that: it denies every property of the block until the structure has loaded, and does so again when the content types of the block or its language change. The limit is 10 seconds each time. It runs for every block, with or without rules. A feature does nothing for it. For the second case it calls `structure.updateProperty`, which also marks the element type as edited in that block's own structure manager. So that open block no longer takes updates of the type from Umbraco's store until it is reopened. Why and how is in the [spec](superpowers/specs/2026-12-27-05a-property-rules-groundwork-design.md#hiding-inside-blocks-an-umbraco-defect-and-its-workaround), the limits are in [CONTRIBUTING.md](../CONTRIBUTING.md#known-limits).

**In the document type editor:**

- `can-hide.ts` decides what a rule can hide, as `HideEligibility` does on the server. Change both, with the same cases in both tests. There are two checks for a property, and a rule that hides must ask the right one:
  - `canHide` (`HideEligibility.CanHide`) only says no for a property that is mandatory in Umbraco. It is for a rule that the server takes into account when it decides whether the property is mandatory. "Show only when" is the only one. The `canHide` of the effective rules, which the applier obeys, is this check.
  - `canHideForGroups` (`HideEligibility.CanHideForGroups`) also says no for a property with a `mandatoryWhen`, one that cannot be used now included. Every other rule that hides must ask this one, on the server, because the applier does not stop it. For a tab or group use `containerHideBlock`, which gives the reason too, and `HideEligibility.CanHide` with the rules of the properties.
- `observePropertyMandatory` follows the mandatory switch in the open property settings, before a save. Show `<doc-type-rules-not-available>` in place of a control that cannot be used; its `reason` is a localisation key, by default the text for a mandatory property.
- A rule that stores the key of another property adds a line to `propertyKeyReferences` (`property-key-references.ts`): `read` gives the keys in a property section, `rewrite` returns a new section with the keys replaced and leaves the given one alone. Without it, a rule that points at an unsaved property loses it when the server gives that property another key. It works for property rules only. The triggers of `showWhen` and `mandatoryWhen` are there. The optional `remove` returns the section without what points at the given keys. Add it when the server ends the rule together with the property it points at, as it does for those two: after a save of the document type the draft calls it with the keys of its own properties that are gone. Keys the draft never saw, such as those of a composition, are not among them. Without `remove` the rule stays. After a save the draft forgets the properties that are gone, so a rule that still points at a deleted one does not move to a property that takes its alias later.
