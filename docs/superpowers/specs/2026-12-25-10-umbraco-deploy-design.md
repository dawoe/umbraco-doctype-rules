# Spec 10: Umbraco Deploy add-on

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2; grows with specs 3 to 8.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
A separate NuGet package, `Umbraco.Community.DocTypeRules.Deploy`, that transfers each document type's rules with Umbraco Deploy (schema deployment, alongside document types).

## Shape
- A Deploy artifact and service connector for the rules record, with a dependency on its document type so it deploys after it.
- Written to disk as part of the schema files so it follows the same workflow as document types.

## To design when picked up
- The exact Deploy extension points and version for Umbraco 17 (Deploy is closed source: check the public docs and the NuGet package's XML docs; decompile only if those fall short).
- Licensing for CI: integration tests that need a Deploy licence may have to be limited to unit tests of the connector.
- Dependencies on user groups (not deployed by Deploy): rely on the "unknown group" warning.

## Tests
Unit for artifact and connector; integration where licensing allows.

## Inspiration
None of the listed packages.
