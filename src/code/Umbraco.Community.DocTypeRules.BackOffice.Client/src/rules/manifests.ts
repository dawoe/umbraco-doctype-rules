export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.DocumentType',
    name: 'Doctype Rules Document Type Workspace Context',
    api: () => import('./rules-workspace.context.js'),
    conditions: [
      {
        alias: 'Umb.Condition.WorkspaceAlias',
        match: 'Umb.Workspace.DocumentType',
      },
    ],
  },
];
