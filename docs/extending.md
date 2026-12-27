# Extending Doctype Rules

This page describes how to add a rule: a control on a Rules tab, the data it stores, and the code that applies it in the content editor. It is for features inside this package and for other packages.

The package ships three rules: Prevent unpublish and Prevent delete, Hide preview button and Hide links, and creation restrictions (see the README: [protection](../README.md#prevent-unpublish-and-prevent-delete), [hiding](../README.md#hide-preview-button-and-hide-links), [creation](../README.md#creation-restrictions)). Their settings are on the Rules tab of a document type; the tab of a property is empty until something registers a control. A complete working example is in [`test-sites/Website-V17/App_Plugins/DocTypeRulesE2E`](../test-sites/Website-V17/App_Plugins/DocTypeRulesE2E): plain JavaScript, a control on each tab and a consumer of the effective rules. It exists for the E2E tests and is not part of the package.

## What you can rely on

The package has not had a stable release, so all of this can still change before the first one.

Meant for other packages:

- The extension types `docTypeRulesDocumentEditor` and `docTypeRulesPropertyEditor`, and what their elements receive.
- The context alias `DocTypeRules.WorkspaceContext` with `ready`, `loadFailed`, `document`, `getDocument`, `setDocument`, `getProperty`, `setProperty`, `getContainer` and `setContainer`.
- The context alias `DocTypeRules.EffectiveRulesContext` with `rules`, `loadFailed`, `onApply` and `forContentType`.
- The shape of the stored rules (below), including the members of the package's own rules:
  - `preventUnpublish`, `preventDelete`, `hidePreview` and `hideLinks` in the `document` section: booleans. `false` is the same as absent and is not written. They are read and written like any other member, in the contexts and in the API. Do not use these names for your own members. `hidePreview` and `hideLinks` only change what the content editor shows; the server does not act on them.
  - `creation` in the `document` section: how often a page of the type may exist. It is absent without a restriction. Otherwise it is `{ "mode": "onceInCms" | "onceUnderParent" | "onceUnderAncestor", "boundaryTypes": ["<document type key>"] }`. `mode` is required. `boundaryTypes` is there with `onceUnderAncestor` only, and needs at least one key of an existing document type that is not an element type; duplicates are dropped. With another mode, a list with keys is rejected and an empty list is accepted and dropped. Unlike the rest of the rules, members you add inside `creation` are not kept.
- The Management API routes (below).

Internal, and changed without notice:

- All C# types, including `IDocTypeRulesService`, the rules classes and the controllers. There is no supported C# API.
- The database table and its EF Core model.
- Every other member of the two contexts, the other manifest aliases, the client classes and the generated client. This includes what the protection rules use to hide menu actions: the condition `DocTypeRules.Condition.DocumentNotProtected` and the global context `DocTypeRules.GlobalContext.ProtectionRules` with its context alias `DocTypeRules.ProtectionRulesContext`. It also includes the condition `DocTypeRules.Condition.NotHiddenByRules` of the hide rules, and the content type filter and notification handlers of the creation restrictions.

The package ships no TypeScript declaration files. A TypeScript consumer declares the types it needs itself and creates a context token from the alias, for example `new UmbContextToken('DocTypeRules.WorkspaceContext')`. In plain JavaScript you pass the alias string to `consumeContext`.

## Add a control to a Rules tab

There are two Rules tabs, and each has its own extension type:

| Tab | Extension type | The control gets |
|---|---|---|
| On a document type | `docTypeRulesDocumentEditor` | No properties. |
| In the settings of a document type's property | `docTypeRulesPropertyEditor` | `propertyUnique` and `propertyAlias`, as properties and as attributes (HTML lowercases the attribute names). |

Every registered control of a type is shown, ordered by `weight`. A control has no save button: the document type's Save button stores the rules.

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
- The document rules have the observable `document`. There is no observable per property or container: read when the control gets its values, and again after writing.
- A property that is not saved yet has a temporary key and may have an empty alias. Pass both to `setProperty`; the rules follow the property to its final key.
- Closing the property settings without Submit discards what was changed there. You do nothing for this.

When the rules can be edited:

- **Controls must be rendered only when the rules context is `ready`.** The two Rules tabs do this for registered controls. Until the stored rules are loaded, and after loading failed, the setters change nothing and log a warning, because saving would otherwise replace the stored rules. Code that uses the context outside these tabs must observe `ready` itself.

Where the tabs appear:

- The tabs exist for document types, not for media or member types.
- An element type has no document rules. A type opened as an element type has no document tab. The property tab is there for element types too.

### Containers

`getContainer` and `setContainer` work like the property methods, for the rules of a tab or group. The package has no extension point for a control on a tab or group yet.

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
- Property rules are stored on the type that owns the property. A composition's property rules therefore apply to every type that uses it. The `document` and `containers` sections of a composition do not.
- Members the package does not know are preserved end to end: the client, the API and the database keep them, so your members need no server code to be stored.
- A set without any data is not stored: the record is deleted.
- Rules of a removed property, tab or group are removed when the document type is saved. Deleting a document type removes its record. It also removes the type from the `boundaryTypes` of other types' creation restrictions; a restriction left without boundary types is removed, with a warning in the log. Making a type an element type removes its document rules.

## Read the rules in the content editor

The context `DocTypeRules.EffectiveRulesContext` on the document workspace holds the effective rules of the open document's type: its own rules plus the property rules of its compositions. It applies nothing itself.

| Member | What it is |
|---|---|
| `rules` | Observable: `{ documentTypeKey, document, properties, containers }`, or `undefined` while the rules load, after loading failed and without a document. |
| `loadFailed` | Observable: whether loading failed. |
| `onApply(callback)` | Runs `callback(rules)` after every change of the open document or its type and after the rules loaded, and at once when registering while there are rules. Returns what unregisters it. |
| `forContentType(key)` | A promise of the rules of any document type, such as the element type of a block; `undefined` when loading failed. |

Use `onApply` for anything you add to the workspace, such as guard rules: the workspace drops those when it opens another document. The callback is synchronous.

**`onApply` is called with `undefined` several times when the editor switches documents, so the callback must be idempotent:** first remove what the previous call added, then add nothing for `undefined`.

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
| `GET /document-type/{key}` | `getRules` | Settings section | `{ rules, warnings }`; 404 for an unknown document type. |
| `PUT /document-type/{key}` with `{ rules }` | `updateRules` | Settings section | The stored `{ rules, warnings }`; 400 when the rules do not fit the document type, 404 for an unknown one. |
| `GET /effective?key=...&key=...` | `getEffectiveRules` | Content section | `{ items }`, one per known document type. At most 40 keys per request. |
| `GET /protected-types` | `getProtectedTypes` | Content section | `{ preventUnpublish, preventDelete }`: the keys of the document types that have each rule. |

The protection rules refuse in Umbraco's notifications, so your code gets the same refusal when it unpublishes or deletes through Umbraco's services:

- `IContentService` returns a result that says the operation was cancelled, with a message of the category `Doctype Rules`.
- `IContentTypeService` gives no message when it refuses to delete a document type. `Delete` returns nothing, and `DeleteAsync` returns only a status: cancelled by a notification, or on Umbraco 17.0.0 success. The message is in Umbraco's event messages. Check whether the document type still exists.

The creation restrictions refuse in two places. Umbraco runs content type filters for the create dialog, and when its content editing service validates the parent of a create, copy, move or restore; the answer there is Umbraco's own, without a message of the package. Code that calls `IContentService` is refused in Umbraco's notifications: `Save` and `Move` return a result that says the operation was cancelled, with a message of the category `Doctype Rules`; `Copy` returns `null` and the message is in Umbraco's event messages. One refused page cancels a whole `Save` of several pages.

The message texts can change.

`PUT` replaces the whole set. It is rejected when a property or container key does not belong to the document type itself, or when an element type gets document rules.

## Add a rule inside this package

A feature that ships with the package adds typed members and server code. The save path stays as it is.

1. **Fields.** Add the members to `DocumentRules`, `PropertyRules` or `ContainerRules` in `*.Core/Rules`. Include each one in that class's `IsEmpty`, or a set that holds only this member is deleted instead of saved.
2. **API.** Add the same members to the matching model in `*.BackOffice/Models` and to `RuleModelMapper`, in both directions; a typed member that is missing there is lost. A `bool` that is left out when `false` gets `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]` on both classes; on `DocumentRulesModel` this also makes it optional in the OpenAPI document. Then [regenerate the client](../CONTRIBUTING.md#management-api). No database migration is needed, the rules are JSON.
3. **Server logic.** Validation goes in `DocTypeRulesService.Validate`. Clean-up of references the rule holds goes in `ContentTypeSavedHandler`. If the rules of compositions must apply in a new way, change `DocTypeRulesService.Merge`. The service has a place for warnings but produces none yet, and it receives the user's group aliases without using them.
4. **Editor control.** Register an extension as above, with its texts in `src/localization/en.ts`. A lazy-loaded chunk that the package needs belongs in `.github/scripts/check-package.ps1` and its test.
5. **Enforcement.** In the editor, use `onApply` of the effective rules context. On the server, handle Umbraco's notifications and read the rules through `IDocTypeRulesService`, or through `IDocTypeRulesStore` when you need every document type that has the rule. A rule that restricts what may happen needs both. A rule that only changes what the editor shows can instead put a condition on one of Umbraco's extensions and read `rules` and `loadFailed` of the effective rules context, as the hide rules do in `src/display`. The protection rules are the example: `Protection` in `*.Core` and `*.Infrastructure`, and `src/protection` in the client, which also covers menus outside the document workspace. A rule about which document types may be created is an `IContentTypeFilter`, as `Creation` in `*.Infrastructure` is; its control is in `src/creation`.
6. **Tests.** Write them first: unit tests for server and client, integration tests, and an E2E test for what the editor sees.

Blocks have no effective rules context of their own yet; `forContentType` gives the rules of an element type.
