# Spec 12: Implementer documentation

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: grows with specs 1 to 11.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
Documentation for implementers under `docs/`, in the style of the reference repository: how to install and configure the package and each rule.

## Pages
- `docs/README.md` (index), `getting-started.md` (install, requirements, database), one page per rule kind, `sync.md` (uSync and Deploy add-ons), `mcp.md`, `how-it-works.md` (storage, what is enforced on the server and what is backoffice only), `troubleshooting.md`.
- The root README: what the package does, install, a short tour, links to docs, and credits to the packages that inspired it (Cogworks.ContentGuard / ContentLock, Content Protector, Our.Umbraco.NodeDefender, DotSee.Discipline, Clip.Umbraco, Umbraco.Community.AdminOnly, Our.Umbraco.ConditionalDisplayers), each next to the feature it inspired.
- The NuGet readme under `src/assets`, and the Umbraco Marketplace file.

## Rules
- Every feature spec updates its own page in the same change; this spec builds the frame, fills the gaps and adds the checks.
- "Hide" and "read-only" pages state plainly that this is not access control.
- CI checks for broken links, as in the reference. Screenshots are optional and added last.

## Inspiration
The reference repository's documentation set.
