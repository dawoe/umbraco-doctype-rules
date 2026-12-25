import type { UmbLocalizationDictionary } from '@umbraco-cms/backoffice/localization-api';

// English texts of the package. Keys are used as `docTypeRules_<key>`.
export default {
  docTypeRules: {
    rulesTab: 'Rules',
    propertyRulesTab: 'Rules',
    noRules: 'No rules are available yet.',
    loadFailed: 'The rules of this document type could not be loaded. Reload the page to edit them.',
    saveFailed: 'The document type was saved, but its rules were not. Save again to retry.',
    saveFailedAfterLeaving:
      'The document type was saved, but its rules were not. Open the document type and set its rules again.',
    saveInvalid: 'The rules were not saved: {0}',
    saveNotFound: 'The rules were not saved: the server does not know this document type.',
  },
} as UmbLocalizationDictionary;
