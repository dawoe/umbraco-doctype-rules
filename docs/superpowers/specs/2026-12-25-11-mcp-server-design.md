# Spec 11: MCP server

Parent: [overall design](2026-12-25-doctype-rules-overall-design.md). Depends on: spec 2; grows with specs 3 to 8.
Status: short spec. The detailed design is written when this piece is picked up, and must respect the decisions in the overall design.

## What
A companion MCP server that lets an AI assistant read and configure Doctype Rules through the package's Management API. Built as Umbraco's docs describe for custom MCP servers: a Node project using `@umbraco-cms/mcp-server-sdk`, scaffolded with `@umbraco-cms/create-umbraco-mcp-server` (https://docs.umbraco.com/umbraco-in-ai/17.latest/mcp/custom-mcp-server).

## Shape
- Lives in this repository (for example `src/mcp/`).
- Tools: get the rules of a document type; set them; per-rule convenience tools where they make an assistant's job clearer (for example "set creation restriction"). All call the endpoints from spec 2.
- Tool descriptions state the tidy-screen limit of hide and read-only.

## To design when picked up
- How end users get and run it: the Umbraco docs page does not say. Check the sibling pages (project template, hosted MCP, configuration) first.
- Authentication (API user versus backoffice user OAuth) as the SDK supports it.
- Tool granularity, and the SDK's test and eval support.
- Whether it can be combined with `@umbraco-cms/mcp-dev` or runs next to it.

## Tests
Unit tests and evals as the SDK supports; one end-to-end run against the test site.

## Inspiration
None of the listed packages.
