# Spec 14: Umbraco 19 support

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 13.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
A release of the package for Umbraco 19 (.NET 11).

## Shape
- Branch `release/v18` from `main` at the last 18 release; `main` moves to Umbraco 19 and package version 19.0. Add `test-sites/Website-V19`.
- Port against `C:\forks\Umbraco-CMS-release-19.0.0`. Known from its CLAUDE.md: `net11.0`; back-office authentication is a single HTTP-only cookie instead of the OpenIddict flow; search moved to `Umbraco.Cms.Search.*`. The package's Management API and its E2E login must follow the new authentication.
- Re-run the save spike and re-check every extension point.

## To design when picked up
- The 18 to 19 diff in the touched areas.
- Impact of the authentication change on the generated API client and the MCP server.

## Tests
The full suite on 19.
