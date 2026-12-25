# Spec 6: Hide and read-only per user group

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
In the property rules view: "hide for user groups" and "read-only for user groups", each a user group picker. For tabs and groups: "hide for user groups", if a workable way is found. Works on document types and on element types used in blocks.

## Behaviour (decided)
- If any of the user's groups is listed, the rule applies. Hidden beats read-only.
- Tidy screen only: no server enforcement. The docs state this is not access control.
- Hide is not offered on a mandatory property or one with a conditional mandatory rule. Read-only is.

## Backoffice
Add `permitted: false` rules to `propertyViewGuard` and `propertyWriteGuard` on the content workspace context, and to the block guards for block content and settings. Only `false` rules are added, so Umbraco's own property permissions keep working. Rules are re-added after the workspace resets.

## To design when picked up
- Tabs and groups: Umbraco has no guard for them and shows a container even when all its properties are hidden. Options: hide every property in it and hide the empty container with a supported hook, or drop tab/group hiding from the first release. Decide after a short look at the tab view code.
- Interaction with Umbraco's built-in per-group property permissions (both can deny; neither can re-allow).
- Validation messages already raised for a property that becomes hidden must be cleared.

## Tests
Vitest for rule building and group resolution; integration for the effective-rules resolution; E2E with two users in different groups, including a property inside a block.

## Inspiration
Umbraco.Community.AdminOnly.
