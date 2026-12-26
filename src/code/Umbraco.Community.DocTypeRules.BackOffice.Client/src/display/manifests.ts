export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'docTypeRulesDocumentEditor',
    alias: 'DocTypeRules.DocumentEditor.Display',
    name: 'Doctype Rules Display Document Editor',
    // Below the protection control.
    weight: 100,
    element: () => import('./display-editor.element.js'),
  },
  {
    type: 'condition',
    alias: 'DocTypeRules.Condition.NotHiddenByRules',
    name: 'Doctype Rules Not Hidden By Rules Condition',
    api: () => import('./not-hidden-by-rules.condition.js'),
  },
];
