export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'icons',
    alias: 'DocTypeRules.Icons',
    name: 'Doctype Rules Icons',
    js: () => import('./icons.js'),
  },
];
