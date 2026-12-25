# Spec 7: Conditional display

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
In the property rules view: "show only when" with a trigger property, a comparison and a value. Works on document types and inside blocks. This spec also defines the condition model that spec 8 reuses.

## Condition model (my call in the overall design)
- One condition per rule; stored as a list so more can be added later.
- Comparisons: equals, does not equal, is empty, is not empty, contains (for multi-value triggers).
- Triggers compare as plain values: boolean, text, number, selected option. Complex editors only support empty / not empty.
- The trigger is on the same document type (compositions included) and varies the same way as the controlled property. Inside a block the trigger is another property of the same block.
- Not offered on a mandatory property. Hidden properties keep their value.

## Backoffice
Observe the trigger value on the content workspace (per variant) and add or remove a `permitted: false` rule on `propertyViewGuard`; the same for block workspaces. Evaluate on load and on every change.

## To design when picked up
- The value normalisation per property editor (how a toggle, dropdown, checkbox list, radio list, textbox and numeric value are read), kept in one shared evaluator used by client and server.
- Chains (A shows B, B shows C) and cycles: detect cycles when saving the rules.
- What the value picker looks like for a dropdown trigger (offer its options) versus free text.
- Whether text comparison ignores case (default: yes).

## Tests
A shared table of evaluator cases run against both the client and server evaluator; Vitest for guard wiring; E2E for toggle, textbox and dropdown triggers, a culture-variant case and a block case.

## Inspiration
Our.Umbraco.ConditionalDisplayers.
