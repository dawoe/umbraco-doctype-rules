# Doctype Rules

Editor guardrails for Umbraco that you configure on the document type itself. Installing the package adds a **Rules** tab to document types and to the settings of their properties. Nothing changes for editors until you switch a rule on, and rules are saved with the document type's own Save button.

## What it does

On a document type:

- **Prevent unpublish and Prevent delete**: pages of the type cannot be unpublished, trashed or deleted. The actions are hidden in the backoffice and refused on the server.
- **Hide preview button and Hide links**: removes the Save and preview button and the Links box from pages of the type.
- **Creation restrictions**: allow a page of the type once in the CMS, once under its parent, or once under an ancestor. Enforced on the server for create, copy, move and restore.

On a property, tab or group, on pages and in blocks:

- **Hide and read-only per user group**: hide a property, tab or group for chosen user groups, or make a property read-only for them.
- **Conditional display** ("Show only when"): show a property only when another property has a certain value.
- **Conditional mandatory** ("Mandatory when"): make a property mandatory when another property has a certain value. Enforced on the server on every way to publish.

The hide rules, read-only and conditional display tidy the editor's screen. They are not access control: the values stay reachable through the API.

Other packages can add their own rules to the Rules tabs.

## Requirements

Umbraco 17 on .NET 10. The package's major version equals the Umbraco major it supports. SQLite and SQL Server are supported.

## Documentation

How each rule behaves, the known limits, and how to extend the package are in the repository:

https://github.com/dawoe/umbraco-doctype-rules
