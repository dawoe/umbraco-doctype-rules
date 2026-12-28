# Doctype Rules

<img src="src/assets/logo.png" alt="Doctype Rules logo" width="96" />

Editor guardrails you configure on the document type itself, for the Umbraco backoffice. NuGet id: `Umbraco.Community.DocTypeRules`.

> **Status: in development. Four rules work: [Prevent unpublish and Prevent delete](#prevent-unpublish-and-prevent-delete), [Hide preview button and Hide links](#hide-preview-button-and-hide-links), [Creation restrictions](#creation-restrictions), and [Hide and read-only per user group](#hide-and-read-only-per-user-group).** The other rules below are planned. There is no stable release.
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
- **A mandatory property cannot be hidden**, and neither can a tab or group that holds one. The setting is switched off there. It can be read-only. A property with a validation pattern can be hidden.
- A rule on a property of a composition applies wherever the composition is used. A rule on a tab or group applies to the type it is set on: when another type adds properties to a tab of the same name, those stay, and so does the tab.
- Umbraco's own property permissions keep working. Both can deny; neither allows what the other denies.
- Groups are stored by their alias, so a rule can move to another environment. A rule that names a group that does not exist does nothing for that group, and the Rules tab shows a warning. So does a hide rule that is ignored because of a mandatory property.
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

## Known limits

- On the first page of each document type in an open content editor, the properties appear when the rules have arrived, after 3 seconds at most. A block shows its properties when its structure has loaded, after 10 seconds at most when a part of it fails to load. This applies with or without rules.

The other limits are in [CONTRIBUTING.md](CONTRIBUTING.md#known-limits).

## Planned rules

All rules are set on the document type (or on one of its properties) and saved with the document type's own Save button.

| Rule | What it does |
|---|---|
| Conditional display | Shows a property only when another property has a certain value, also inside blocks. |
| Conditional mandatory | Makes a property mandatory only when another property has a certain value, also inside blocks. |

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

Inspiration for [Hide and read-only per user group](#hide-and-read-only-per-user-group): [Umbraco.Community.AdminOnly](https://www.nuget.org/packages/Umbraco.Community.AdminOnly) (hiding for non-administrators) and [Umbraco.Community.PropertyVisibility](https://www.nuget.org/packages/Umbraco.Community.PropertyVisibility) (removing tabs and groups from the editor). No code is copied.

## License

[MIT](LICENSE)
