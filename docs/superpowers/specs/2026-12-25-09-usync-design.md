# Spec 9: uSync add-on

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2; grows with specs 3 to 8.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
A separate NuGet package, `Umbraco.Community.DocTypeRules.uSync`, that exports and imports each document type's rules with uSync, so rules travel with the document types.

## Shape
- One uSync item per rules record, keyed by document type key, imported after document types.
- The stored JSON already uses environment-stable references (user group aliases, document type keys, property type keys).
- Deleting a rules record on the source removes it on import, following uSync's usual delete handling.

## To design when picked up
- Own handler and serializer versus attaching the rules to the document type's uSync file. An own handler is the expected choice (no dependency on uSync's document type file format).
- Which uSync major matches Umbraco 17, and the dependency range.
- Import order and what happens when the document type is missing on the target.
- Test site set-up with uSync installed.

## Tests
Unit for serializer round trip; integration for export, import, change detection and delete.

## Inspiration
None of the listed packages.
