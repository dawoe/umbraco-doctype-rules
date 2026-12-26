export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'docTypeRulesDocumentEditor',
    alias: 'DocTypeRules.DocumentEditor.Protection',
    name: 'Doctype Rules Protection Document Editor',
    weight: 200,
    element: () => import('./protection-editor.element.js'),
  },
  {
    type: 'condition',
    alias: 'DocTypeRules.Condition.DocumentNotProtected',
    name: 'Doctype Rules Document Not Protected Condition',
    api: () => import('./document-not-protected.condition.js'),
  },
  {
    type: 'globalContext',
    alias: 'DocTypeRules.GlobalContext.ProtectionRules',
    name: 'Doctype Rules Protection Rules Context',
    api: () => import('./protection-rules.context.js'),
  },
];
