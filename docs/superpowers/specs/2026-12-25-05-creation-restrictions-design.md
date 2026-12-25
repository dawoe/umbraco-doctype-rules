# Spec 5: Creation restrictions

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
One setting on the document type "Rules" tab: no restriction, once in CMS, once under parent, once under ancestor. "Once under ancestor" also asks for one or more boundary document types. Not offered on element types.

## Behaviour (decided)
- Once in CMS: one item of this type in the content tree.
- Once under parent: one among the children of the same parent.
- Once under ancestor: walk up to the nearest ancestor of a boundary type; allowed only if no other item of this type exists anywhere below it. No boundary ancestor: allowed.
- Items in the recycle bin do not count. Restore is blocked when it would exceed the limit. Copy and move are checked like create.

## Server
- An `IContentTypeFilter` registered with `builder.ContentTypeFilters()` removes the type from the "create" lists (`FilterAllowedAtRootAsync`, `FilterAllowedChildrenAsync`). It must pass media and member types through untouched, and cope with a null parent content key.
- Notification handlers for save (new items), copy, move and restore from the recycle bin enforce the same rule, because direct service calls skip the filter and the filter is not told which item is moving (it could count the item itself).

## To design when picked up
- The counting queries (by content type and path) and their indexes.
- Two editors creating at the same time: accept the small race or lock.
- What existing content that already exceeds a newly set limit means (default: nothing is removed; further creation is blocked).
- Blueprints (default: do not count).

## Tests
Unit for each mode; integration for filter and each handler including recycle bin, copy, move, restore and the self-count on move; E2E that the type disappears from the create dialog.

## Inspiration
Clip.Umbraco, DotSee.Discipline.
