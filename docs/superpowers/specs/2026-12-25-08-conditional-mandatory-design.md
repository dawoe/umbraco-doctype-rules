# Spec 8: Conditional mandatory

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2, and the condition model of spec 7.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
In the property rules view: "mandatory when" with the same condition model as spec 7. Only offered when the property is not marked mandatory. Works on document types and inside blocks.

## Behaviour
- A property with both conditional display and conditional mandatory is mandatory only when both conditions hold.
- Not combinable with hide-for-groups.
- Saving a draft is never blocked; publishing is, as with Umbraco's own mandatory.

## Backoffice
Add and remove a validation message on `UMB_VALIDATION_CONTEXT` at the property's data path (built with `UmbDataPathPropertyValueQuery`) as the condition and the value change. Show the mandatory marker while the condition holds, if a supported way exists.

## Server
Publish-time check that holds outside the backoffice too. Candidates, to be chosen when picked up:
- decorate `IContentEditingService.ValidateCreateAsync` / `ValidateUpdateAsync` to return property-level errors that the backoffice shows on the field, plus a `ContentPublishingNotification` handler as the backstop for direct service calls and scheduled publishing (message only, no field marker);
- the notification handler alone (simpler, message only).
Per-property validators cannot do this: they do not see sibling values.

## To design when picked up
- The choice above, and how to decorate a service registered with `AddUnique` without losing the original.
- "Empty" per property editor (shared with spec 7's evaluator).
- Server-side evaluation inside block values (walk block JSON by element type).
- Per-culture evaluation for variant properties.

## Tests
The shared evaluator table; integration for publish, scheduled publish and block content; E2E for message, marker and blocked publish.

## Inspiration
Our.Umbraco.ConditionalDisplayers (the conditional idea); validation is this package's own.
