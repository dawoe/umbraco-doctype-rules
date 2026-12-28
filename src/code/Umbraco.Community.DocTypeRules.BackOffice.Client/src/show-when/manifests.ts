export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'docTypeRulesPropertyEditor',
    alias: 'DocTypeRules.PropertyEditor.ShowWhen',
    name: 'Doctype Rules Show Only When Property Editor',
    weight: 200,
    element: () => import('./show-when-editor.element.js'),
  },
];
