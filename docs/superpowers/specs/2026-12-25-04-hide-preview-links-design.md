# Spec 4: Hide preview / links

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2 (foundation, built).
GitHub issue: #5. Status: built; see [As built](#as-built).

Lines marked **(my call)** were decided by the author of this spec, not by the product owner. Everything about
Umbraco's behaviour comes from reading the Umbraco 17.4.2 client source, not from running it; the plan must prove
each point with a test.

## Intent

Not every page is a page. A settings node, a data folder or a page that only feeds another page has no address of
its own worth showing and nothing to preview. The Save and preview button and the Links box then only invite
questions: the preview shows an error or an empty template, the link leads nowhere useful. This piece lets the
person who builds the site take both away for a document type.

It is a tidy-screen rule. It changes what the content editor shows and nothing else.

## Goals

- Two rules on a document type: **Hide preview button** and **Hide links**. Each is a switch, off by default.
- In the content editor of a page of that type, the Save and preview button, respectively the Links box, is not
  there.
- Neither is ever visible for a moment on a page whose type hides it (chosen by the product owner: wait, then
  show).
- A page of a type without the rules looks as it does without the package, apart from the short wait below.

## Non-goals

- Enforcement on the server. A preview address that someone has keeps working, and Umbraco's API still returns the
  addresses of a page.
- Hiding a page's address everywhere. It still shows in a link picker and on the redirect dashboard.
- A rule per page or per user group. The rule is per document type and holds for everyone, administrators included.
- Element types. The Rules tab already shows a text for them and the server already rejects document rules on them.
- Refreshing an open content editor when the rule is changed elsewhere (foundation limit, see Known limits).
- The box with redirects that Umbraco 18 adds to the Info tab (`Umb.WorkspaceInfoApp.Document.RedirectManagement`).
  Whether Hide links also hides it is decided in the Umbraco 18 piece (spec 13).

## Anti-goals

- The button or the box gone on pages whose type does not have the rule, because the package could not load its
  rules.
- Presenting this as security. The README and the text under the switch say that it only tidies the screen.

## Behaviour

"The type hides preview" means: the page's own document type has Hide preview button. The rules of a composition do
not apply to the types that use it (foundation rule for document-level rules).

| In the content editor of a page | Save and preview button | Links box on the Info tab |
|---|---|---|
| The rules of the page's type are still loading | not there | not there |
| Loaded, the type has neither rule | there | there |
| Loaded, the type hides preview | not there | there |
| Loaded, the type hides links | there | not there |
| The rules could not be loaded | there | there |
| Another page is opened in the same editor | both gone until that page's rules are known, then as above |

- **The wait** is the one request for effective rules that the editor already makes for every page since the
  foundation. Rules of a type that were loaded before in the same editor are known at once, so there is no wait.
- **A new page** that has not been saved yet follows the same table: its document type is known from the start.
- **The preview button's dropdown** goes with the button. Umbraco draws the preview options, also those another
  package adds, inside the button's own element.
- **Trashed pages** have no preview button in Umbraco already; the rule changes nothing there.
- **Nothing else changes:** Save, Save and publish, the other boxes of the Info tab, the tree, collections, the
  publish and schedule dialogs. None of those offers a preview or shows the Links box in Umbraco 17.

### What the editor sees

- **Rules tab** of a document type: a box "Content editor" with two switches, each with one line of explanation:
  - *Hide preview button*: "The Save and preview button is not shown on pages of this type. This only tidies the
    screen: a preview address that someone already has keeps working."
  - *Hide links*: "The Links box on the Info tab is not shown on pages of this type. This only tidies the screen:
    the address of a page can still be seen elsewhere, for example in a link picker."
  They save with the document type's Save button, like every rule. The box follows the layout of the "Protection"
  box and comes after it **(my call)**.
- **Content editor:** as in the table. Nothing is shown in place of what is hidden.
- A rule changed in the Settings section shows when the page is opened in the Content section afterwards, in the
  same browser tab. A content editor that stays open does not follow: one in another tab or of another user, and the
  one behind the document type dialog that opens from a page's Info tab. Those show it after leaving the Content
  section or a refresh.

## Approaches

**What decides, and when** (chosen by the product owner: wait, then show):

1. **A condition on Umbraco's two extensions, not permitted until the rules are known (chosen).** No flash of a
   button that should not be there. The price: on every page of every type the button and the box appear a moment
   after the rest of the editor, and they depend on the package's rules request answering or failing.
2. **The same condition, permitted until the rules say otherwise.** Nothing waits. Rejected by the product owner: on
   a type with the rule the button shows for a moment and can be clicked.
3. **Guard rules or CSS from the effective rules context's `onApply`.** Umbraco has no guard for workspace actions
   or info apps, and both elements sit in shadow roots the package does not own. Rejected.
4. **Replacing Umbraco's manifests with the package's own.** Rejected: it breaks when Umbraco changes them, and it
   takes over other packages' preview options.

**Where the rules come from** (my call):

1. **The effective rules context of the document workspace (chosen).** It already loads the rules of the open
   page's type, guards against the data of a previous page, and says when loading failed. No new request and no new
   endpoint.
2. **A list of types per rule, like `GET /protected-types`.** That endpoint exists because protection conditions run
   for every tree item and row. These two conditions run once per open editor, so the list buys nothing.

## Design

### Rules model

- `DocumentRules` gets `HidePreview` and `HideLinks` (bool, JSON `hidePreview`, `hideLinks`). `false` is the same
  as absent: `IsEmpty` treats it so and it is not written to the JSON.
- `DocumentRulesModel`, `RuleModelMapper` and `OptionalRulesDocumentFilter` get the same members, the way
  `preventUnpublish` and `preventDelete` have them; the client in `src/api` is regenerated.
- No new validation: the foundation already rejects document rules on an element type and drops them when a type
  becomes one.
- No migration: the members live in the JSON of the existing row.
- The effective rules of a type already carry its own document rules, so `GET /effective` needs no change.
- Nothing on the server reads the two members.

### Backoffice client

In a new folder `src/display` **(my call)**, next to `src/protection`.

- **Control.** One element registered as `docTypeRulesDocumentEditor`, alias `DocTypeRules.DocumentEditor.Display`,
  built like the protection control: it consumes the rules workspace context, observes `document`, and writes
  `hidePreview` / `hideLinks` with `setDocument`; switching off writes `undefined` so an empty section is removed.
  The switches carry `data-mark="dtr-hide-preview"` and `data-mark="dtr-hide-links"`. Texts in
  `src/localization/en.ts`. Its weight puts it after the protection control.
- **Condition** `DocTypeRules.Condition.NotHiddenByRules`, with config `rule`: `preview` or `links`.
  - It consumes `UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT` and observes `rules` and `loadFailed` together.
  - The decision is a plain function with unit tests:
    `permitted = loadFailed || (rules !== undefined && rules.document?.[member] !== true)`,
    where the member is `hidePreview` for `preview` and `hideLinks` for `links`.
  - `UmbConditionBase` starts not permitted, which is the waiting state. When the context goes away, the condition
    is not permitted again.
  - The context sets `rules` to `undefined` as soon as another page is opened, so the condition turns off before
    the new page's rules arrive. Umbraco's workspace actions and info apps cope with a condition that turns off and
    on again (unlike workspace views); the plan proves it in the E2E test that goes from one page to another.
  - The condition is also created where there is no document workspace (Umbraco creates every condition of an
    extension). There the context never arrives, it stays not permitted, and Umbraco's own workspace condition
    hides the extension anyway.
- **Appending.** At start-up, after the manifests are registered, the package appends the condition, with a new
  config object each, to:
  - `Umb.WorkspaceAction.Document.SaveAndPreview` (rule `preview`);
  - `Umb.WorkspaceInfoApp.Document.Links` (rule `links`).

  Not to `Umb.Document.WorkspaceActionMenuItem.SaveAndPreview`, which the short spec named: hiding that menu item
  leaves the button, and hiding the button removes the menu.
- **No change to the effective rules context.** `rules`, `loadFailed` and the `document` section are public
  contract already.

### Docs

- README: the feature under its own heading, with the sentence that it is not access control and the limits below;
  the status line names two working rules.
- `docs/extending.md`: `hidePreview` and `hideLinks` in the list of members of the `document` section.
- CLAUDE.md: status, the `src/display` folder, and what bit during the build. CONTRIBUTING.md where it lists the
  rules or the limits.
- `.github/scripts/check-package.ps1` and its tests: the new chunks.

### Known limits

- **A preview address keeps working**, and so does the preview window's own menu once a preview is open.
- **A page's address is still shown** in the link picker, the multi URL picker and the redirect dashboard.
- **The package now sits between Umbraco and its preview button.** When the package's client fails to start its
  context in the document workspace (not: when the rules request fails, that shows both), the button and the box
  stay away on every page. No timeout is built for that **(my call)**: the context and the condition ship in the
  same bundle, and an E2E test on a type without the rule fails when it happens. If wrong: a broken package build
  hides preview site-wide until it is fixed or uninstalled.
- **An open content editor does not follow a rule change**: one made in another tab, by another user, or in the
  document type dialog opened from the page's own Info tab. It shows after leaving the Content section or a refresh
  (foundation limit; not fixed here **(my call)** because the usual flow, through the Settings section, works).
- **Umbraco 17.0.0 to 17.4.1** were not read. The two aliases are those of 17.4.2 and 18.3.0; on a version where an
  alias does not exist, appending does nothing and that rule has no effect.
- **A third-party extension** that offers preview under its own alias is not hidden.

## Done when

- Both switches are on the Rules tab of a document type, absent for element types, and save with the type.
- The API stores and returns both members, and leaves them out when off.
- On a page of a type with a rule, the button respectively the box is never rendered, also not while loading; on a
  page of a type without, both are there; going from one to the other in the same editor, both ways, gives the
  right result each time.
- When the effective rules request fails, both are shown.
- README, `docs/extending.md`, CONTRIBUTING.md and CLAUDE.md describe the feature, and say that it is not access
  control.

## Tests

Written first.

- **Unit (server):** `IsEmpty` with the new members; the serializer leaves them out when off; the mapper in both
  directions; the OpenAPI document has them optional.
- **Integration:** a save through the API with each member keeps it and returns it in the rules and in the
  effective rules; document rules with these members on an element type are rejected (existing rule, one case
  added).
- **Unit (client):** the decision function for every row of the Behaviour table, per rule; the condition with a
  stubbed context: not permitted at first, permitted after rules without the member, not permitted with it,
  permitted on `loadFailed`, not permitted again when rules go back to `undefined` and when the context goes away;
  the control reads, writes and clears the members; appending targets exactly the two aliases with separate config
  objects; the manifest test for the new aliases.
- **E2E** (`tests/display.spec.ts`, with the shared fixture):
  - both switches on, save, reload: still on;
  - a page of that type has no Save and preview button and no Links box, and a page of another type has both;
  - only Hide preview on: the Links box is there, and the other way round;
  - open the page with the rule, then a page without from the tree, then back: right each time;
  - switch the rules off in the Settings section: both are back when the page is opened again;
  - with the effective rules request made to fail (route intercepted), both are shown.

## Left to the builder

Class and file names inside `src/display`, the headline and weight details of the control, how the condition merges
the two observables, whether the two E2E "no button" checks need a wait on the effective rules response to be
meaningful (a check for absence right after navigation passes before anything has loaded), and the wording of the
docs.

## Inspiration

None of the listed packages.

## As built

Where the text above differs, this section and the code are right.

1. **The OpenAPI filter needed no change.** It already makes every member of `DocumentRulesModel` that is left out
   when off optional.
2. **Browser tests and the wait.** On a page that hides both, nothing visible proves that its rules arrived. Those
   checks wait for the rules response and one second. The other checks first look at what must be visible.
3. **The browser tests were seen failing** with the decision forced to "always shown" (five tests) and to "shown only
   when loading failed" (five tests).
4. **Not checked in a browser:** Umbraco versions other than 17.9, and the case where the package's context does not
   start.
5. **The decision goes by the rules whenever they are known**, and by the failure only while they are not:
   `rules !== undefined ? member !== true : loadFailed`. The formula under Design let an earlier failed load show the
   button for an instant on the next page, because the context sets its two values one after the other. The Behaviour
   table is unchanged.
