import type { UmbLocalizationDictionary } from '@umbraco-cms/backoffice/localization-api';

// English texts of the package. Keys are used as `docTypeRules_<key>`.
export default {
  docTypeRules: {
    rulesTab: 'Rules',
    propertyRulesTab: 'Rules',
    noRules: 'No rules are available yet.',
    saveFailed: 'The document type was saved, but its rules were not. Save again to retry.',
    saveInvalid: 'The rules were not saved: {0}',
  },
} as UmbLocalizationDictionary;
