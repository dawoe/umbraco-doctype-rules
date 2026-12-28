# Doctype Rules

<img src="src/assets/logo.png" alt="Doctype Rules logo" width="96" />

Editor guardrails you configure on the document type itself, for the Umbraco backoffice. NuGet id: `Umbraco.Community.DocTypeRules`.

> **Status: in development. Six rules work: [Prevent unpublish and Prevent delete](#prevent-unpublish-and-prevent-delete), [Hide preview button and Hide links](#hide-preview-button-and-hide-links), [Creation restrictions](#creation-restrictions), [Hide and read-only per user group](#hide-and-read-only-per-user-group), [Conditional display](#conditional-display), and [Conditional mandatory](#conditional-mandatory).** There is no stable release.
>
> Installing the package gives you a **Rules** tab on document types and in the settings of their properties, and the package's own database table and API. The tabs on a document type and on its properties have the settings of those rules. Nothing changes for editors until you switch a rule on. Other packages can add controls to these tabs, see [Extending Doctype Rules](docs/extending.md).

## Prevent unpublish and Prevent delete

Some pages must never go offline or disappear: the home page, a settings page, a page that a hard-coded link points to. Mark their document type and the pages are protected.

Open the document type in the Settings section, go to the **Rules** tab, and find the box **Protection**. It has two switches, both off by default:

- **Prevent unpublish**: pages of this type cannot be unpublished.
- **Prevent delete**: pages of this type cannot be moved to the recycle bin or deleted.

Save the document type. The rule counts for all pages of that type. Element types have no such switches. A rule set on a composition does not apply to the document types that use it: set it on each document type.

### What is refused

The server refuses these, also for calls that do not come from the backoffice but go through Umbraco's content services. A page "below" another page means any page under it, at any depth.

| Action | Refused when |
|---|---|
| Unpublish a page, entirely or one language of a multi-language page | The page has Prevent unpublish, or a published page below it has it. |
| Move a page to the recycle bin | The page has Prevent delete, or it is published and has Prevent unpublish. Or a page below it has Prevent delete, or a published page below it has Prevent unpublish. |
| Delete a page, from the recycle bin or directly through the API | The page or a page below it has Prevent delete. For a page that is not in the recycle bin also: it or a page below it is published and has Prevent unpublish. |
| Empty the recycle bin | A page in it has Prevent delete. Nothing is deleted. |
| Delete a document type | The document type, or one that inherits from it, has either rule and pages of it exist, in the recycle bin too. Or a page of those types has a page below it that has Prevent delete, or is published and has Prevent unpublish. |
| Unpublish on a scheduled date | As for unpublish. The page stays published. Umbraco clears the date and does not try again. Only the log shows the refusal. |

So a protected page also protects the pages above it. Unpublishing one language of a page above is refused even when the protected page below does not have that language.

Not refused: publishing, saving, moving, copying, sorting, rollback and restoring from the recycle bin. A page of a type that got Prevent delete while it was in the recycle bin can be restored, but not deleted, and it blocks emptying the recycle bin.

**Nobody is exempt, administrators included.** To unpublish or delete a protected page, first switch the rule off on its document type.

### What editors see

The menus of a page (tree, page header, collection card and row) no longer offer:

- **Unpublish**, also under the Save and publish button, when the page has Prevent unpublish.
- **Trash**, when the page has Prevent delete, or is published and has Prevent unpublish.
- **Delete** in the recycle bin, when the page has Prevent delete.

These stay visible and the server refuses them:

- The actions on a page above a protected page. The menus look at the page's own document type only.
- The bulk actions Unpublish and Trash. Protected pages are refused one by one, the others go through. For Unpublish, Umbraco also shows its success message.
- **Empty recycle bin**.
- **Unpublish at** in the schedule dialog.

A refusal is a message with the headline "Doctype Rules" that names the reason. For unpublish and for emptying the recycle bin, Umbraco shows its own general error next to it.

A rule you change applies to the menus in the same browser tab at once. Another tab or another user sees it after a refresh. The same is true for a page that someone else publishes: a menu that was already built can still offer, or miss, **Trash**. While the rules are loading, or when they cannot be loaded, the actions are shown. In all these cases the server decides.

Limits:

- Code that suppresses Umbraco's notifications, and direct changes to the database, are not stopped.
- Moving a protected published page under a page that is not published takes it offline. This is not refused.
- Deleting a language removes that language's version of a protected page. This is not refused.
- If the stored rules of a document type cannot be read, its pages are protected by both rules until they are repaired. The log names the document type. To repair them, switch a rule on on its Rules tab and save the document type. Then switch off the rules you do not want and save again.
- If the rules cannot be read at all, for example because the rules table could not be created, unpublishing and deleting fail for every page. The log says so. Publishing still works. While Umbraco is still starting, nothing is protected in that case.
- On sites where a document type has one of these rules, the backoffice sends one small request for each page it shows in the tree or in a collection, once per page. For the published state of a page with Prevent unpublish it sends one more. Sites without these rules send no such requests.
- On Umbraco 17.0.0, the content type service reports success when it refuses to delete a document type. The document type and its pages stay. What the backoffice shows there has not been checked.

## Hide preview button and Hide links

Not every page is a page. A settings node or a data folder has nothing to preview and no address worth showing. Mark its document type and the content editor no longer offers either.

Open the document type in the Settings section, go to the **Rules** tab, and find the box **Content editor**. It has two switches, both off by default:

- **Hide preview button**: the **Save and preview** button, with its menu of preview options, is not shown on pages of this type.
- **Hide links**: the **Links** box on the Info tab is not shown on pages of this type.

Save the document type. The rule counts for all pages of that type and for every user, administrators included. Element types have no such switches. A rule set on a composition does not apply to the document types that use it.

**This tidies the screen. It is not access control.** Nothing is enforced on the server:

- A preview address that someone already has keeps working.
- The address of a page is still shown elsewhere, for example in a link picker and on the redirect dashboard.
- A preview button that another package adds under its own name is not hidden.

To never show the button or the box for a moment on a page that hides it, the content editor shows both only once it knows the rules of the page's document type. So on every page they appear a moment after the rest of the editor. When the rules cannot be loaded, both are shown.

A rule you change in the Settings section shows when you open the page in the Content section afterwards. A content editor that stays open does not follow: one in another browser tab or of another user, and the one behind the document type dialog that opens from a page's Info tab. They show the change after leaving the Content section or a refresh.

## Creation restrictions

Some pages must exist once: one home page, one settings page, one news overview per site. Say so on their document type, and editors can no longer create a second one.

Open the document type in the Settings section, go to the **Rules** tab, and find the box **Creation**. The dropdown **Allow this page** has these options:

| Option | A new page of this type is allowed when |
|---|---|
| **Without restriction** (default) | always |
| **Once in the CMS** | no page of this type exists anywhere in the content tree |
| **Once under the same parent** | no page of this type exists under the same parent, or at the root for a page at the root |
| **Once under an ancestor** | see below |

**Once under an ancestor** asks for **Boundary document types**. Umbraco looks from the parent of the new page upwards, the parent included, for the nearest page of one of these types. That page marks the part of the site. The new page is allowed when no page of its type exists anywhere below it. Without such a page, also at the root, the new page is allowed. A type can be its own boundary type.

Save the document type. The rule counts for every user, administrators included. Pages in the recycle bin do not count. Published or not makes no difference, and a page with several languages counts once. Only the page's own document type counts: a rule set on a composition or a parent type does not apply to the types that use it. Element types have no such setting, and media and member types cannot be restricted.

### What is refused

| Action | Checked as |
|---|---|
| Create a page, also from a blueprint | a new page under the chosen parent |
| Copy (Duplicate) a page | a new page under the target. The pages below it are checked the same way, under their copied parent |
| Move a page | a new page under the target. The page that moves, and what is below it, does not count |
| Restore a page from the recycle bin | a new page under the parent it is restored to |

Not checked: moving to the recycle bin, deleting, sorting, publishing, unpublishing and saving a page that exists. Pages that are already over the limit when you switch the rule on stay as they are. The type is only no longer offered there.

The server refuses these, also for code that calls Umbraco's content service. A new page that such code saves in one call together with its new, not yet saved parent is only checked for **Once in the CMS**. When one call saves several pages and one of them is over the limit, none of them is saved.

### What editors see

- **Create:** the type is not in the create dialog where it is at its limit. When no type is left, Umbraco shows its usual text for that case, which says that no document types are allowed there and points to the document type settings. It does not mention the limit.
- **Duplicate to** and **Move to** of one page: **a refused copy or move shows no message at all.** Nothing is copied or moved. Umbraco switches its own error message off for these two actions, and the package cannot add one.
- **Duplicate to** and **Move to** for several selected pages: Umbraco shows its general "not permitted" text for each refused page. The other pages are copied or moved.
- **Restore:** Umbraco's general error "Operation not permitted". It does not say why.
- **A copy with a refused page below it** succeeds without that page and without what is below it. The message with the headline "Doctype Rules" names the reason.
- **Code** that calls the content service gets the reason: "A page of type "Settings" already exists. Only one is allowed in the CMS."

A refused move, the actions on several pages, restore and the message of a partial copy have been read in Umbraco's source, not tried in a browser.

Limits:

- Two editors who create at the same moment can both succeed. Nothing is locked. The next create is refused; delete the extra page.
- A move or restore checks the page you move, not the restricted pages below it. Restoring a branch that holds the old settings page, after a new one was made, gives two.
- The **Create** button of a list view loads its list of types once. After you trash the only page, the type returns there when you open the list again. The create dialog of the tree asks every time.
- The move and duplicate dialogs still offer every target. The refusal comes when you confirm.
- Code that moves a page with Umbraco's `IContentEditingService`, outside a request of the Management API, counts the moving page itself and can be refused. `IContentService.Move` is not affected.
- Blueprints are not counted, and you can always make a blueprint of a restricted type.
- When the stored rules cannot be read, nothing is restricted. This is the opposite of Prevent unpublish and Prevent delete: a page too many can be deleted, a site where nobody can create pages cannot be used. The log says so. While Umbraco is starting, nothing is restricted either.
- When the rules can be read but counting the pages fails, for example because of a database error, the create dialog still offers the type, and the log has an error. Creating, copying, moving or restoring a page counts again, and fails when that count fails too.
- Code that suppresses Umbraco's notifications, and direct changes to the database, are not stopped.

## Hide and read-only per user group

**This is a tidy-screen feature, not access control.** A hidden or read-only value is still sent to the browser, saved with the page and reachable through the Management API. Nothing is enforced on the server.

Some fields are only for some people: SEO fields for the marketing group, settings for developers, a legal text that an editor may read but not change. Say per property, tab or group for which user groups it is hidden, and per property for which user groups it is read-only.

The settings are on the **Rules** tabs, in the Settings section:

- **A property:** open its settings and go to the **Rules** tab. The box **User groups** has **Hide for user groups** and **Read-only for user groups**.
- **A tab or group:** the **Rules** tab of the document type has the box **Tabs and groups**. Each of the type's own tabs and groups has **Hide for user groups**. A tab or group of a composition is set on the composition.

Save the document type. Element types have these settings too, so the rules also work inside blocks. Whoever edits document types can pick user groups, also without access to the Users section.

### What editors get

- A rule applies when at least one of the user's groups is chosen. A user in several groups gets the most restrictive result. Hidden wins over read-only.
- **There is no bypass.** Administrators are a user group like any other.
- A hidden property is not shown. Its value stays in the page and is saved unchanged.
- A read-only property is shown and cannot be edited, the way Umbraco shows a property that a user may not write.
- A hidden tab or group is not shown, with everything in it. A hidden tab takes its groups with it.
- **A mandatory property cannot be hidden**, and neither can one with a [Mandatory when](#conditional-mandatory) rule, nor a tab or group that holds one of them. The setting is switched off there. Such a property can be read-only. A property with a validation pattern can be hidden.
- A rule on a property of a composition applies wherever the composition is used. A rule on a tab or group applies to the type it is set on: when another type adds properties to a tab of the same name, those stay, and so does the tab.
- Umbraco's own property permissions keep working. Both can deny; neither allows what the other denies.
- Groups are stored by their alias, so a rule can move to another environment. A rule that names a group that does not exist does nothing for that group, and the Rules tab shows a warning. So does a hide rule that is ignored because of a mandatory property or a **Mandatory when** rule.
- When the rules cannot be loaded, nothing is hidden and nothing is read-only.

### Limits

- Not access control.
- A property that is hidden for a user is still validated, by its validation pattern and by its property editor's own rules, such as a maximum length. A value that someone else entered and that breaks them stops this user's publish, without a visible field.
- A changed rule shows after leaving the Content section or a browser refresh. A change to the user groups of a user shows after a refresh. The list of user groups on the Rules tabs is also read once per browser page: a new group shows after a refresh.
- After a tab or group was hidden, a change to the document type does not reach a page that is already open. Open the page again.
- A document type whose tabs and groups are all hidden for a user gives an empty Content view.
- Removing tabs and groups uses an Umbraco method that is not a documented extension point. When it does not exist, the fields are still hidden, the empty tab or group stays, and the editor is told once per browser session: "Tabs and groups could not be hidden on this Umbraco version." This has been tried in a browser on Umbraco 17.9.0 only.
- Blueprints: rules do not apply in the blueprint editor.
- In blocks: the first property of a block in a block grid with inline editing, and a rich text block outside its dialog, do not follow the rules. An inline block that was dragged does not follow a rule that changes until you leave the Content tab and come back. See [CONTRIBUTING.md](CONTRIBUTING.md#known-limits).

## Conditional display

Some fields only make sense after another field has a certain value: a link picker when "Show button" is on, or a set of fields per choice in a dropdown. Say so on the property, and the content editor shows it only then.

Open the document type in the Settings section, open the settings of the property, go to the **Rules** tab, and find the box **Show only when**:

- **Property**: the property it depends on, called the trigger below. **None** is no rule.
- **Is**: how the value of the trigger is compared. What you can choose depends on the trigger, see the table.
- **Value**: what it is compared with. For a dropdown or checkbox list you choose one of its options, for other triggers you type it.

Submit the property settings and save the document type. A rule that is not complete is not set, and the box says so; a rule that was set before then stays. **Remove** takes the rule away.

The property appears and disappears while the editor works, without a save. It follows a text field with every key, and a number field when the editor leaves it.

**This tidies the screen. It is not access control.** Nothing is enforced on the server. A hidden property keeps its value: it is saved, it is published, and it can be read and changed through Umbraco's API. A site that must not show the value checks the trigger in its template.

### Comparisons

| Trigger | Comparisons |
|---|---|
| True/false | is on, is off |
| Textbox, textarea, radio button list, email address | equals, does not equal, is empty, is not empty |
| Integer, decimal | equals, does not equal, is empty, is not empty |
| Dropdown, checkbox list, tags | contains, does not contain, is empty, is not empty |
| Every other property editor, those of other packages included | is empty, is not empty |

- A toggle without a value is off.
- Text is compared without looking at upper and lower case or at spaces around it.
- Numbers are compared as numbers: `1.0` equals `1`. `0` is a value, not empty.
- **Contains** looks for one whole option or tag, upper and lower case included.
- An empty trigger equals and contains nothing, so **does not equal** and **does not contain** hold for it.

### Which property can be the trigger

- It is on the same document type or on one of its compositions. A rule on a property of a composition is set on the composition, applies to every type that uses it, and can only look at properties of that composition and of its own compositions.
- For a property that varies by language, each language follows its own value of the trigger. The trigger may also be one that does not vary. A property that does not vary cannot depend on one that does.
- A property that varies by segment cannot have the rule and cannot be a trigger.
- Its value counts, not whether it is visible. So A can show B, and B can show C. Properties that depend on each other in a circle are refused when you save, with a message that names them. The document type itself is saved then, the rules are not.

It works in blocks too. Set the rule on a property of the element type. The trigger is another property of the same part of the block: content with content, settings with settings. It cannot be a property of the page or of another block.

### When the property is shown anyway

A rule that cannot be used is ignored, and the property is shown. The Rules tab of the property then has a warning, when:

- the property is mandatory. Umbraco does not publish a page while a mandatory property is empty, so it cannot be hidden. Its box says that the rule is not available. To remove a rule that is still there, switch mandatory off first;
- the comparison no longer fits the trigger, because its property editor changed;
- the trigger or the property started to vary in a way that no longer fits.

The last two also stop later saves: until the rule is changed or removed, the rules of that document type cannot be saved again. The document type itself is saved, and a message gives the reason. The box of the property says that its rule no longer fits, or shows the property it depends on as not available. A rule on a property that became mandatory does not stop anything.

When the trigger is removed from the document type or the composition, the rule is removed with it, and the log has a warning. When the rules cannot be loaded, every property is shown.

Limits:

- A property has one condition. "And" and "or" are not possible.
- Tabs and groups cannot have a condition.
- A hidden property is still validated by its validation pattern and by its property editor, for example on a maximum length. A hidden value that breaks them stops publishing, and the editor does not see the field.
- An inline block that was dragged to another place does not follow its trigger until the editor leaves the Content tab and comes back.
- In a block grid with inline editing, the first property of a block cannot be hidden. In the block's dialog it can.
- In the rich text editor, the rules apply in the dialog of a block.
- Rules do not apply in the blueprint editor.
- A rule you change in the Settings section shows after leaving the Content section or a refresh when a page of that type was already open.

## Conditional mandatory

Some fields must be filled in only in some cases: a button text when "Show button" is on, or a reason when the status is "Rejected". Say so on the property, and a page cannot be published while that field is empty.

Open the document type in the Settings section, open the settings of the property, go to the **Rules** tab, and find the box **Mandatory when**. You choose a **Property** (the trigger), how it is compared and a **Value**, as for conditional display: see [Comparisons](#comparisons) and [Which property can be the trigger](#which-property-can-be-the-trigger). The one difference is that properties may depend on each other in a circle here.

Submit the property settings and save the document type. A rule that is not complete is not set, and the box says so; a rule that was set before then stays. **Remove** takes the rule away.

**This is enforced on the server**, unlike hide and read-only per user group and conditional display, which only tidy the screen. While the condition holds and the field is empty:

- Publishing is refused, whichever way it is done: in the backoffice, on a scheduled date, with **Publish with descendants**, through the API, and by code that calls Umbraco's content service.
- **Nobody is exempt, administrators included.**
- A draft can always be saved.

### What editors see

- A field on the screen gets the asterisk and the message that Umbraco gives a mandatory field. They come and go while the editor works, without a save. A text trigger is followed with every key, a number when the editor leaves the field.
- A field on a tab that is not open shows nothing until the page is saved or published. Then its tab gets a badge, and the field says "Value cannot be empty" when the tab is opened, until it is filled. This can happen after a plain **Save** too, because Umbraco checks the fields then as well. The page is saved all the same.
- A field whose editor has no message of its own for a missing value, such as tags or an upload field, says "Value cannot be empty" after a refused publish.
- In a block, the asterisk is there when the block is open. A refused publish marks the block and the field, also in a block that was never opened. The dialog of a block does not close on **Submit** while the field is empty, as with a field that is always mandatory.
- When the condition stops, the asterisk and the messages go, and the page can be published.

### What counts as empty

What Umbraco calls empty for a mandatory property of that kind. Some cases to know:

- **True/false:** a toggle that was never set is empty. One that was saved as off is filled for the server. The backoffice is stricter: with the toggle on the screen it asks to turn it on, and in a block it refuses a toggle that is off. It does the same for a toggle that is always mandatory.
- **Rich text:** a text that was typed and then cleared can leave an empty paragraph (`<p></p>`). The server calls that filled, the editor on the screen does not.
- **Number:** `0` is a value.

### Languages and blocks

- For a property that varies by language, each language that is published is checked with its own values. An empty field in another language refuses nothing.
- A property that does not vary is checked when the default language is published, and with any language while the page is not published yet.
- **A page can be live in another language with the field empty while the rule holds**, when the trigger does not vary by language and the field does. Say that "Show button" is the same for every language, and "Button text" is not. French is published with the button off and no text. Then an editor turns the button on, fills in the English text and publishes English only. The button is now on for every language, and the French page shows it without a text. Nothing is refused, and nothing is marked. Less often, French is published on its own while the button in the draft differs from the live one: the draft counts, not what is live. To prevent both, let the trigger vary by language too, or publish all languages together after a change of the trigger.
- In blocks, set the rule on a property of the element type. The trigger is another property of the same part of the block: content with content, settings with settings. Blocks inside blocks are checked too. A block that was not created for a language is not checked for it.

### Together with the other rules

- **Show only when** on the same property: it is mandatory only while it is shown.
- **Hide for user groups:** not possible for a property with this rule, nor for a tab or group that holds one, because an editor could then be refused for a field that is not on the screen. The setting is switched off there. A hide rule that was stored before is ignored, with a warning on the Rules tab.
- **Read-only for user groups** can be combined. A user for whom the field is read-only cannot publish the page while it is empty.

### When the rule is not used

The rule is ignored, with a warning on the Rules tab of the property, when:

- the property is mandatory in Umbraco. Its box then says that the rule is not available. To remove a rule that is still there, switch mandatory off first;
- the comparison no longer fits the trigger, because its property editor changed;
- the trigger or the property started to vary in a way that no longer fits.

The last two also stop later saves of the rules of that document type until the rule is changed or removed, as for [conditional display](#when-the-property-is-shown-anyway).

When the trigger is removed from the document type or the composition, the rule is removed with it, and the log has a warning. When the rules cannot be read, nothing is mandatory through this rule, publishing goes on, and the log has an error. They are read again after 30 seconds. Rules that were read before a failure stay in force until rules, document types or data types change, for at most five minutes. While Umbraco is starting, nothing is mandatory through this rule either.

Limits:

- A property has one condition. "And" and "or" are not possible.
- **Some refusals do not say which field is empty.** The editor then gets only the general message "Invalid document". It happens for:
  - a field that does not vary by language, in a block list that all languages share, when another language than the default one is published first;
  - the settings of a block in an area of a block grid;
  - a field that varies by language, in a block on a page that does not vary, or inside a block that does not;
  - a field that does not vary by language, in a block list with a value per language, when another language than the default one is published first;
  - tags in a block from which the last tag was removed.

  In the first two cases Umbraco publishes the page when the field is always mandatory. This rule is stricter.
- In blocks, publishing from code, on a schedule or with descendants is stricter than Umbraco's own mandatory. On a page without languages, Umbraco publishes an empty mandatory field in a block there; with this rule it is refused.
- When a block that was not created for the language comes before the block with the empty field, Umbraco marks the wrong block. It does so for its own mandatory too.
- The marks in the editor were tried in a browser on Umbraco 17.9 only. For 17.0 to 17.8 they rest on Umbraco's source and on unit tests.
- On Umbraco 17.0.2, an empty field that varies by language on a tab that is not open is refused without a mark. On 17.4.2 and later it is marked. The first has been read in the source, not tried.
- For a property editor of another package that does not take part in Umbraco's validation, the publish is refused and the tab has its badge, but the field itself shows no text.
- When the condition stops, every message on that field goes, also one about something else, such as a text that is too long. The server checks that again at the next publish. A check that only the editor of another package does in the browser is not repeated until the field is opened again.
- When a scheduled publish is refused, Umbraco clears the date and does not try again. Only the log shows it.
- A property that another package hides stays mandatory.
- When another package or your own code registers its own `IPropertyValidationService` after this package does, the server no longer enforces the rule. The log has a warning when Umbraco starts: "could not confirm that "mandatory when" is enforced".
- In a media item or a member, blocks with the rule are checked by the server too, but nothing shows beforehand that the field is mandatory. This has been read in the source, not tried.
- Nothing is marked in the blueprint editor.
- A rule you change in the Settings section shows after leaving the Content section or a refresh when a page of that type was already open. The server uses it at once; with more than one server, the others follow as soon as Umbraco tells them.

## Known limits

- On the first page of each document type in an open content editor, the properties appear when the rules have arrived, after 3 seconds at most. A block shows its properties when its structure has loaded, after 10 seconds at most when a part of it fails to load. This applies with or without rules.

The other limits are in [CONTRIBUTING.md](CONTRIBUTING.md#known-limits).

## Planned

Add-ons for uSync and Umbraco Deploy, and an MCP server, are planned as separate packages. The design and the specification per rule are in [docs/superpowers/specs](docs/superpowers/specs/), starting with the [overall design](docs/superpowers/specs/2026-12-25-doctype-rules-overall-design.md).

## Requirements

- Umbraco 17
- .NET 10

Umbraco 18 and 19 follow after the first release. The package's major version equals the Umbraco major it supports.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for how to build, test and release, and for the [known limits](CONTRIBUTING.md#known-limits).

## Credits

Doctype Rules brings ideas from these packages together in one place:

- [Cogworks.ContentGuard](https://www.nuget.org/packages/Cogworks.ContentGuard) and its community fork ContentLock (page locking)
- [Content Protector](https://www.nuget.org/packages/ContentProtector) (blocking actions on selected nodes)
- [Our.Umbraco.NodeDefender](https://www.nuget.org/packages/Our.Umbraco.NodeDefender) (stopping editors from deleting nodes)
- [DotSee.Discipline](https://www.nuget.org/packages/DotSee.Discipline) (node-count restriction and delete protection)
- [Clip.Umbraco](https://www.nuget.org/packages/Clip.Umbraco) (maximum item count per document type)
- [Umbraco.Community.AdminOnly](https://www.nuget.org/packages/Umbraco.Community.AdminOnly) (hiding tabs and properties from non-admins)
- [Our.Umbraco.ConditionalDisplayers](https://www.nuget.org/packages/Our.Umbraco.ConditionalDisplayers) (showing properties based on other values)

Inspiration for [Hide and read-only per user group](#hide-and-read-only-per-user-group): [Umbraco.Community.PropertyVisibility](https://www.nuget.org/packages/Umbraco.Community.PropertyVisibility) (removing tabs and groups from the editor). No code is copied.

## License

[MIT](LICENSE)
