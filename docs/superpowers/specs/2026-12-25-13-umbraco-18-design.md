# Spec 13: Umbraco 18 support

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: the first release (specs 1 to 12).
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
A release of the package for Umbraco 18.

## Shape
- Branch `release/v17` from `main` at the last 17 release; `main` moves to Umbraco 18 and package version 18.0. Add `test-sites/Website-V18`; the 17 test site stays on `release/v17`.
- Port against `C:\forks\Umbraco-CMS-release-18.3.0`: re-check every Umbraco manifest alias, guard API, notification and service the package relies on, and re-run the save spike (create, update, rejected save).
- New in 18 (decided): the protection rules of spec 3 are offered on element types that can be used in the library.
- Conditional mandatory (spec 8) wraps `IPropertyValidationService`, which differs in 18.3.0:
  - `IsPropertyDataValid` takes an `IPublishableContentBase` in place of an `IContent`.
  - `IsPropertyValid` is obsolete and goes in Umbraco 20.
  - Whether a property is required is decided per segment (`ShouldValidateAsRequired`): only the default segment of a property can be. The package looks at the default segment only.
- Add-ons and MCP server follow with their own 18-compatible versions.

## To design when picked up
- What changed between 17 and 18 in the touched areas (a diff of the local sources).
- How library element types work in 18 and which notifications cover unpublish and delete there.
- Whether both lines can share code or simply diverge by branch (default: diverge, cherry-pick fixes).

## Tests
The full suite on 18, plus tests for library element types.
