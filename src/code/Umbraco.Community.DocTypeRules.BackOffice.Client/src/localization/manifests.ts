export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'localization',
    alias: 'DocTypeRules.Localization.En',
    name: 'Doctype Rules English Localization',
    meta: {
      culture: 'en',
    },
    js: () => import('./en.js'),
  },
];
