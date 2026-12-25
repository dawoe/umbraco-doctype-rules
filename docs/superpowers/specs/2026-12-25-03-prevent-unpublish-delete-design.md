# Spec 3: Prevent unpublish / delete

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
Two checkboxes on the document type "Rules" tab: prevent unpublish, prevent delete. Not offered on element types.

## Behaviour (decided)
- Prevent delete blocks delete and move to recycle bin. A protected page also protects its ancestors from being trashed or deleted, and blocks emptying the recycle bin if a protected item is in it.
- Prevent unpublish blocks unpublish (any culture) and trashing a published page.
- No bypass, administrators included. To remove such a page, switch the rule off on the document type.

## Backoffice
Append a custom "not protected" condition to `Umb.EntityAction.Document.Unpublish`, `Umb.Document.WorkspaceActionMenuItem.Unpublish`, `Umb.EntityAction.Document.RecycleBin.Trash` and `Umb.EntityAction.Document.Delete`. The condition reads the document's type from the entity content type context. Bulk actions (`Umb.EntityBulkAction.Document.Unpublish`, `.Trash`) and collection table rows cannot be hidden reliably; there the server refuses.

## Server
Cancel `ContentUnpublishingNotification`, `ContentMovingToRecycleBinNotification`, `ContentDeletingNotification` and `ContentEmptyingRecycleBinNotification` with a clear message naming the document type and the rule. Recycle and delete notifications carry only the top item, so descendants are checked with a query by document type under the path, not by loading the tree.

## To design when picked up
- The descendant query and its cost on large trees.
- Wording of messages; how a bulk refusal reads when only some items are protected.
- Whether unpublishing one culture of a multi-language page counts (default: yes, blocked).

## Tests
Unit for the decision logic; integration for each notification including descendants and recycle bin; E2E that the actions are gone and a bulk attempt is refused.

## Inspiration
Content Protector, Our.Umbraco.NodeDefender, DotSee.Discipline, Cogworks.ContentGuard / ContentLock.
