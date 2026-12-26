export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.Document',
    name: 'Doctype Rules Document Workspace Context',
    api: () => import('./effective-rules.context.js'),
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Document' }],
  },
];
