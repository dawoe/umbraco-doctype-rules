# Spec 4: Hide preview / links

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
Two checkboxes on the document type "Rules" tab: hide the preview button, hide the links box. Not offered on element types. Backoffice only; nothing is enforced on the server, and preview URLs still work for anyone who has one.

## Backoffice
Append a custom condition to `Umb.WorkspaceAction.Document.SaveAndPreview`, `Umb.Document.WorkspaceActionMenuItem.SaveAndPreview` and `Umb.WorkspaceInfoApp.Document.Links`, driven by the effective rules of the document's type.

## To design when picked up
- Whether any other preview entry point exists in 17 (for example in a collection or tree action) and should follow.
- Behaviour while effective rules are still loading (default: show nothing extra, then hide; no flicker of the button if avoidable).

## Tests
Vitest for the condition; E2E that both disappear for a type with the rule and remain for one without.

## Inspiration
None of the listed packages.
