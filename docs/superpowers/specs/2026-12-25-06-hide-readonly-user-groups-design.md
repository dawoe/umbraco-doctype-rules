# Spec 6: Hide and read-only per user group

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2 and
[spec 5a](2026-12-27-05a-property-rules-groundwork-design.md). Issue: #7.
Status: built; see [As built](#as-built).

## Intent

A document type often has fields that only some people should deal with: SEO fields for the marketing group, a
technical settings tab for developers, a legal text an editor may read but not change. Today every editor sees and can
edit all of them. This piece lets the person who builds the site say, per property, tab or group, for which user
groups it is hidden, and per property for which user groups it is read-only.

It tidies the screen. It is not access control: the values are still sent to the browser, saved with the page and
reachable through the Management API. Every text about this feature says so.

## Goals

- Per property: "Hide for user groups" and "Read-only for user groups".
- Per tab and per group: "Hide for user groups".
- On document types and on element types, so it works on pages and inside blocks.
- Stored with the document type's own Save button.

## Non-goals

- Server enforcement of any kind.
- A bypass for administrators (decided: administrators are a user group like any other).
- Rules per user, per language or per page.
- "Show only for" lists. A rule names the groups that do not get the property.

## Anti-goals

- An editor who cannot publish because a field they cannot see fails validation.
- A page that loses a value because its property or tab was hidden.
- Anything in the UI or docs that suggests this protects data.

## Behaviour

- A rule applies when at least one of the user's groups is in its list. A user in several groups gets the most
  restrictive result. Hidden beats read-only.
- A hidden property is not shown. Its value stays in the page and is saved unchanged.
- A read-only property is shown and cannot be edited, the way Umbraco shows a property the user may not write.
- A hidden tab or group is not shown, with everything in it. A tab hidden for a user takes its groups with it.
- A mandatory property cannot be hidden, and neither can a tab or group that holds one (spec 5a). It can be
  read-only. A property with a validation pattern can be hidden. A property with a conditional mandatory rule cannot;
  spec 8 adds that, because its rule arrives with that piece.
- Umbraco's own property permissions per user group keep working. Both can deny; neither re-allows what the other
  denied.
- A rule on a property of a composition applies wherever the composition is used. A rule on a tab or group applies to
  that tab or group of the type it is set on: when another type contributes properties to a tab of the same name,
  those stay, and so does the tab.
- A rule that names a user group that does not exist is ignored for that group, and the Rules view shows a warning
  naming the alias. Groups are stored by alias, so a rule travels between environments.
- When the rules cannot be loaded, nothing is hidden and nothing is read-only.

## Approaches

Properties have one sensible way: Umbraco's property view and write guards, the hook its own permissions use. The
choice was for tabs and groups, for which Umbraco has no hook.

1. **Remove the tab or group from the editor's in-memory structure (chosen by the product owner).** This is what
   Umbraco.Community.PropertyVisibility does: `structure.removeContainer(typeKey, containerKey,
   { preventRemovingProperties: true })`. The tab is gone, its properties and values stay. The method exists in 17.0.2
   and 17.4.2 but is not a documented extension point.
2. **Hide every property in it.** Supported API only, but the empty tab or group box stays visible.
3. **Leave tabs and groups out.** Nothing half-working, and the original brief is not met.

## Design

### Rules model

`PropertyRules` gets `hideForGroups` and `readOnlyForGroups`, `ContainerRules` gets `hideForGroups`: each a list of
user group aliases, left out when empty. Each member is added to its class's `IsEmpty`, its API model and
`RuleModelMapper`.

Validation on save: an alias is a non-empty string of at most 255 characters without white space at the start or end; duplicates are removed; an empty list is
dropped. An unknown group is not refused (the group may exist on another environment). A hide rule on a property that
cannot be hidden is not refused either (spec 5a says why).

When a user group is deleted, nothing is cleaned up: the alias stays and the warning shows.

### Server

- `GroupRulesContributor : IEffectiveRulesContributor` turns the stored lists into what the current user gets. In the
  effective rules a property has `hidden: true` and/or `readOnly: true`, a container `hidden: true`; the group lists
  are not sent to the content editor. `hidden` is not set when `HideEligibility.CanHide` says no. A container is not
  `hidden` when it holds such a property.
- The effective rules now differ per user. The cache of stored rules stays per document type; the contributor runs per
  request.
- `GET /user-groups`: alias and name of every user group, for the picker. Access: the same policy as the rules
  endpoints (access to the document types tree). Umbraco's own list of user groups needs the Users section, which a
  person who edits document types may not have.
- Warnings, through an `IRuleWarningProvider` of spec 5a: a group alias that does not exist (per property or
  container, naming the alias), and a hide rule that is ignored because the property is mandatory or the tab or group
  holds a mandatory property.

### Document type editor

- Property Rules view: a box "User groups" with two pickers, "Hide for user groups" and "Read-only for user groups".
  Registered as `docTypeRulesPropertyEditor`, alias `DocTypeRules.PropertyEditor.UserGroups`.
- Document type Rules tab: a box "Tabs and groups" that lists the type's own tabs and groups, in order, groups
  indented under their tab, each with a "Hide for user groups" picker. Registered as `docTypeRulesDocumentEditor` with
  `forElementTypes: true`, alias `DocTypeRules.DocumentEditor.Containers`. A tab or group of a composition is not
  listed: it is edited on the composition. A tab or group that is not saved yet is listed with its temporary key; the
  rules follow it to its final key, as property rules do.
- The picker is the package's own element `doc-type-rules-user-group-input`: it lists the groups from
  `GET /user-groups`, shows a stored alias without a group as "<alias> (unknown)" and stores aliases.
- Under both hide pickers, the text: "Hiding tidies the screen. It does not protect the value."
- A hide picker is disabled, with the element and text from spec 5a, when the property (or a property in the tab or
  group) is mandatory. For a property this follows the mandatory switch in the open settings without a save.

### Content editor

One feature class, `GroupRulesFeature`, registered on `onApply` for the page and for each block part (spec 5a).

- Properties: decisions `view: false` for `hidden`, `write: false` for `readOnly`, for every culture, through the
  applier.
- Tabs and groups: through the applier's `removeContainers`:
  - also hides every property of the container with view decisions, so that a failing removal still hides the fields;
  - after the structure has loaded, calls `structure.removeContainer(typeKey, key, { preventRemovingProperties: true })`
    for each hidden container still present, again on every structure emission (compositions load later, blocks
    reload);
  - when the method does not exist: properties stay hidden, the emptied tab or group stays visible, the console gets
    one error and the user one notification per browser session, "Tabs and groups could not be hidden on this Umbraco
    version.";
  - when the method throws: the same fallback for that container, a console error, no notification, and another try
    on the next structure emission. Umbraco also throws when the type is not in the structure yet, which happens
    while another document loads, so a throw does not prove an unsupported version;
  - a property in a removed container that fails validation makes Umbraco throw "Could not find the declared container
    of id ..." in an unhandled promise. A `window` listener for `unhandledrejection` marks exactly that error as
    handled, and only for container ids this package removed.
- Read-only uses Umbraco's own rendering: editors that support read-only show it, others get Umbraco's overlay.

### Docs

README section "Hide and read-only per user group", with the tidy-screen statement first, the limits below, and
Umbraco.Community.AdminOnly and Umbraco.Community.PropertyVisibility under Inspiration. `docs/extending.md`:
the new members, the warnings and `GET /user-groups`. `CLAUDE.md` and `CONTRIBUTING.md` as usual.

### Known limits

- Not access control.
- A changed rule shows after leaving the Content section or a browser refresh, like every effective rule.
- After a tab or group was hidden, a change to the document type does not reach a page that is already open; reopen
  it.
- A type whose every tab and group is hidden for a user keeps an empty Content view.
- Removing tabs and groups relies on an Umbraco method that is not a documented extension point; each Umbraco minor is
  checked by the browser tests before it is called supported.
- Block limits of spec 5a:
  - the first property of an inline block grid block, and rich text blocks outside their dialog;
  - a block shows no properties until its structure has loaded, or for 10 seconds when a composition fails to load;
  - removing a tab or group changes the structure, so the fields of the block are created again and a field that has
    the focus loses it;
  - an inline block that was dragged does not follow a rule that changes until the editor leaves the Content tab and
    comes back. What was hidden stays hidden.
- A property hidden for a user is still validated: by its validation pattern and by its property editor's own rules
  (for example a maximum length). A value another user entered that breaks them stops this user's publish without a
  visible field.
- Document blueprints: rules do not apply in the blueprint editor.
- A user's groups are read when the rules load; a change to a user's groups shows after a refresh.

### From building spec 5a

- The typed group lists do not reach the effective rules by themselves. Add `hidden` and `readOnly` to the effective
  classes, their API models and the mapper; `GroupRulesContributor` fills them.
- Register the feature's contexts for the page and the block with the class itself, not with an import: a feature that
  registers after the rules arrived makes its properties flash.
- `removeContainers` does not exist yet; this piece adds it to `PropertyRuleApplier`.
- Once the "Tabs and groups" control is registered, every element type has a Rules tab.
- This piece gives the first warnings, so it owns how the list looks: styling and a cue that it is a warning. Today
  `render-warnings.ts` renders a plain list.
- This piece adds a browser test that the client validation message of a property is cleared when the property becomes
  hidden, on a page and in a block. Only unit tests cover that now.
- The first spec that adds a non-nullable member to an effective or section model also adds an OpenAPI assertion that
  fails when the model is missing from the list of `OptionalRulesDocumentFilter`. With `hidden` and `readOnly` that is
  probably this one.

## Done when

- A user in a listed group does not see the property, tab or group on a page and in a block; another user does.
- A read-only property cannot be edited by a listed user, and its value is saved unchanged.
- A page saved and published by a user who sees less keeps every hidden value.
- A hide setting is disabled on a mandatory property, and a stored one is ignored with a warning.
- A Settings-only user can pick user groups.

## Tests

- Vitest: the feature's decisions from effective rules, container removal with a fake structure (present, already
  gone, method missing, method throws), the rejection listener, the picker's value handling, the containers list.
- NUnit: the contributor (several groups, hidden beats read-only, `canHide`, conditional mandatory, container with a
  mandatory property, unknown alias), validation, warnings.
- Integration: `GET /effective` for two users in different groups; `GET /user-groups` with Settings access only;
  composition property rule; warnings.
- Browser, with two users in different groups created by the tests: property hidden, property read-only, tab hidden,
  group hidden, value survives a save by the restricted user, a property and a group inside a block (dialog and inline
  block list), first load without a flash (the field is never attached), disabled picker on a mandatory property.

## Left to the builder

- The layout of the "Tabs and groups" box.
- How the two test users are created and removed in the browser tests.
- Whether the rules of an unsaved tab or group need more than Umbraco keeping the client's container key (spec 5a
  says they do not); a browser test with a new tab decides.

## Inspiration

Umbraco.Community.AdminOnly (hiding for non-administrators) and Umbraco.Community.PropertyVisibility (removing tabs
and groups from the workspace structure). No code is copied.

## As built

Where the text above differs, this section and the code are right.

1. **No `GroupRulesFeature` class.** `GroupRulesDocumentContext` and `GroupRulesBlockContext` in `src/groups` register on
   `onApply` and call `applyGroupRules`.
2. **The "Tabs and groups" control** reads the structure from the document type workspace context. The label of a row is
   the name of the tab or group, with "Hide for user groups" below it.
3. **An unsaved tab or group** needs no change to the rules draft: its rule is stored under the key the client gave it.
4. **Test users** are deleted through a test-only endpoint of the test site, because Umbraco refuses to delete a user who
   has logged in.
5. **One more known limit:** a control on a Rules tab can show an old selection when the rules are loaded again while it
   is on screen (a save of the same type in another workspace).
