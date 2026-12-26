export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'docTypeRulesDocumentEditor',
    alias: 'DocTypeRules.DocumentEditor.Protection',
    name: 'Doctype Rules Protection Document Editor',
    element: () => import('./protection-editor.element.js'),
  },
];
