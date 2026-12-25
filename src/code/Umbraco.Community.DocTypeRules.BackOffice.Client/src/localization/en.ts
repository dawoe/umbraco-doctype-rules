import type { UmbLocalizationDictionary } from '@umbraco-cms/backoffice/localization-api';

// English texts of the package. Keys are used as `docTypeRules_<key>`.
export default {
  docTypeRules: {
    rulesTab: 'Rules',
    propertyRulesTab: 'Rules',
    noRules: 'No rules are available yet.',
    loading: 'Loading rules…',
    elementType: 'Element types have no document-level rules.',
    loadFailed: 'The rules of this document type could not be loaded. Reload the page to edit them.',
    saveFailed: 'The document type was saved, but its rules were not. Save again to retry.',
    saveFailedAfterLeaving:
      'The document type was saved, but its rules were not. Open the document type and set its rules again.',
    saveInvalid: 'The rules were not saved: {0}',
    saveNotFound: 'The rules were not saved: the server does not know this document type.',
    saveNotRecognised:
      'The document type was saved, but its rules were not: Doctype Rules does not work with this version of Umbraco.',
    changedElsewhere: 'The rules of this document type were changed elsewhere. Saving will replace them with yours.',
    reloadFailed:
      'This document type was saved elsewhere and its rules could not be reloaded. Saving may replace rules you have not seen.',
  },
} as UmbLocalizationDictionary;
