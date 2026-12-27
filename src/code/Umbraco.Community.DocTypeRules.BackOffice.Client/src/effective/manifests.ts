import { DocTypeRulesBlockRulesContext } from './block-rules.context.js';

export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.Document',
    name: 'Doctype Rules Document Workspace Context',
    api: () => import('./effective-rules.context.js'),
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Document' }],
  },
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.BlockRules',
    name: 'Doctype Rules Block Workspace Context',
    // The class itself, never an import: a lazy context arrives after Umbraco's property list has run.
    api: DocTypeRulesBlockRulesContext,
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Block' }],
  },
];
