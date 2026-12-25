# Doctype Rules

<img src="src/assets/logo.png" alt="Doctype Rules logo" width="96" />

Editor guardrails you configure on the document type itself, for the Umbraco backoffice. NuGet id: `Umbraco.Community.DocTypeRules`.

> **Status: in development.** The solution, build pipeline and release process are in place. The rules below are planned and not built yet; there is no release on NuGet to install.

## Planned rules

All rules are set on the document type (or on one of its properties) and saved with the document type's own Save button.

| Rule | What it does |
|---|---|
| Prevent unpublish / delete | Pages of the type cannot be unpublished or deleted, in the backoffice and on the server. |
| Hide preview / links | Hides the preview button and the links box for the type. |
| Creation restrictions | Allow a type once in the CMS, once under its parent, or once under an ancestor of a chosen type. |
| Hide and read-only per user group | Hides a property, tab or group, or makes a property read-only, for chosen user groups. Keeps the editing screen tidy; it is not access control. |
| Conditional display | Shows a property only when another property has a certain value, also inside blocks. |
| Conditional mandatory | Makes a property mandatory only when another property has a certain value, also inside blocks. |

Add-ons for uSync and Umbraco Deploy, and an MCP server, are planned as separate packages. The design and the specification per rule are in [docs/superpowers/specs](docs/superpowers/specs/), starting with the [overall design](docs/superpowers/specs/2026-12-25-doctype-rules-overall-design.md).

## Requirements

- Umbraco 17
- .NET 10

Umbraco 18 and 19 follow after the first release. The package's major version equals the Umbraco major it supports.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for how to build, test and release.

## Credits

Doctype Rules brings ideas from these packages together in one place:

- [Cogworks.ContentGuard](https://www.nuget.org/packages/Cogworks.ContentGuard) and its community fork ContentLock (page locking)
- [Content Protector](https://www.nuget.org/packages/ContentProtector) (blocking actions on selected nodes)
- [Our.Umbraco.NodeDefender](https://www.nuget.org/packages/Our.Umbraco.NodeDefender) (stopping editors from deleting nodes)
- [DotSee.Discipline](https://www.nuget.org/packages/DotSee.Discipline) (node-count restriction and delete protection)
- [Clip.Umbraco](https://www.nuget.org/packages/Clip.Umbraco) (maximum item count per document type)
- [Umbraco.Community.AdminOnly](https://www.nuget.org/packages/Umbraco.Community.AdminOnly) (hiding tabs and properties from non-admins)
- [Our.Umbraco.ConditionalDisplayers](https://www.nuget.org/packages/Our.Umbraco.ConditionalDisplayers) (showing properties based on other values)

## License

[MIT](LICENSE)
