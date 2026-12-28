import { GroupRulesBlockContext, GroupRulesDocumentContext } from './group-rules.context.js';

export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.GroupRules.Document',
    name: 'Doctype Rules Group Rules Document Workspace Context',
    // The class itself, never an import: a lazy context arrives after the rules, and hidden properties flash.
    api: GroupRulesDocumentContext,
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Document' }],
  },
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.GroupRules.Block',
    name: 'Doctype Rules Group Rules Block Workspace Context',
    api: GroupRulesBlockContext,
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Block' }],
  },
  {
    type: 'docTypeRulesPropertyEditor',
    alias: 'DocTypeRules.PropertyEditor.UserGroups',
    name: 'Doctype Rules User Groups Property Editor',
    weight: 200,
    element: () => import('./property-groups-editor.element.js'),
  },
  {
    type: 'docTypeRulesDocumentEditor',
    alias: 'DocTypeRules.DocumentEditor.Containers',
    name: 'Doctype Rules Tabs and Groups Editor',
    weight: 50,
    meta: { forElementTypes: true },
    element: () => import('./containers-editor.element.js'),
  },
];
