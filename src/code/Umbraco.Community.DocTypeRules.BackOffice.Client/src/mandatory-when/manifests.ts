import {
  DocTypeRulesMandatoryWhenBlockContext,
  DocTypeRulesMandatoryWhenDocumentContext,
} from './mandatory-when.context.js';

// The context of a property is not here: property-editor-uis.ts registers it, for the property editors that exist.
export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'docTypeRulesPropertyEditor',
    alias: 'DocTypeRules.PropertyEditor.MandatoryWhen',
    name: 'Doctype Rules Mandatory When Property Editor',
    weight: 150,
    element: () => import('./mandatory-when-editor.element.js'),
  },
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.MandatoryWhen.Document',
    name: 'Doctype Rules Mandatory When Document Workspace Context',
    // The class itself, never an import: a lazy context registers after the rules arrived, and markers appear late.
    api: DocTypeRulesMandatoryWhenDocumentContext,
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Document' }],
  },
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.MandatoryWhen.Block',
    name: 'Doctype Rules Mandatory When Block Workspace Context',
    // The class itself, never an import: a lazy context registers after the rules arrived, and markers appear late.
    api: DocTypeRulesMandatoryWhenBlockContext,
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Block' }],
  },
];
