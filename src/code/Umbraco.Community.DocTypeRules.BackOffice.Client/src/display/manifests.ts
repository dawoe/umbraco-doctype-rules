export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'docTypeRulesDocumentEditor',
    alias: 'DocTypeRules.DocumentEditor.Display',
    name: 'Doctype Rules Display Document Editor',
    // Below the protection control.
    weight: 100,
    element: () => import('./display-editor.element.js'),
  },
];
