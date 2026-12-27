export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'docTypeRulesDocumentEditor',
    alias: 'DocTypeRules.DocumentEditor.Creation',
    name: 'Doctype Rules Creation Document Editor',
    // Below the display control.
    weight: 50,
    element: () => import('./creation-editor.element.js'),
  },
];
