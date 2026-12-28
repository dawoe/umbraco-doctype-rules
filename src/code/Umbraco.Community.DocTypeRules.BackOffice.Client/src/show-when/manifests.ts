import { DocTypeRulesShowWhenBlockContext, DocTypeRulesShowWhenDocumentContext } from './show-when.context.js';

export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'docTypeRulesPropertyEditor',
    alias: 'DocTypeRules.PropertyEditor.ShowWhen',
    name: 'Doctype Rules Show Only When Property Editor',
    weight: 200,
    element: () => import('./show-when-editor.element.js'),
  },
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.ShowWhen.Document',
    name: 'Doctype Rules Show Only When Document Workspace Context',
    // The class itself, never an import: a lazy context registers after the rules arrived, and properties flash.
    api: DocTypeRulesShowWhenDocumentContext,
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Document' }],
  },
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.ShowWhen.Block',
    name: 'Doctype Rules Show Only When Block Workspace Context',
    // The class itself, never an import: a lazy context registers after the rules arrived, and properties flash.
    api: DocTypeRulesShowWhenBlockContext,
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Block' }],
  },
];
