export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'docTypeRulesPropertyEditor',
    alias: 'DocTypeRules.PropertyEditor.MandatoryWhen',
    name: 'Doctype Rules Mandatory When Property Editor',
    weight: 150,
    element: () => import('./mandatory-when-editor.element.js'),
  },
];
