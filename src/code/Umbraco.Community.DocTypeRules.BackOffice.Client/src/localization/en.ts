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
    // The next two are {0} in the texts below them.
    namedDocumentType: 'The document type "{0}"',
    unnamedDocumentType: 'The document type',
    saveFailed: '{0} was saved, but its rules were not. Save again to retry.',
    saveFailedAfterLeaving: '{0} was saved, but its rules were not. Open the document type and set its rules again.',
    saveInvalid: '{0} was saved, but its rules were not: {1}',
    saveNotFound: '{0} was saved, but its rules were not: the server does not know this document type.',
    saveNotRecognised:
      '{0} was saved, but its rules were not: Doctype Rules does not work with this version of Umbraco.',
    changedElsewhere: 'The rules of this document type were changed elsewhere. Saving will replace them with yours.',
    reloadFailed:
      'This document type was saved elsewhere and its rules could not be reloaded. Saving may replace rules you have not seen.',
    protectionHeadline: 'Protection',
    preventUnpublish: 'Prevent unpublish',
    preventUnpublishDescription:
      'Pages of this type cannot be unpublished. A published page can also not be moved to the recycle bin, and a page above it cannot be unpublished or trashed.',
    preventDelete: 'Prevent delete',
    preventDeleteDescription:
      'Pages of this type cannot be moved to the recycle bin or deleted. A page above it can also not be trashed or deleted.',
    displayHeadline: 'Content editor',
    hidePreview: 'Hide preview button',
    hidePreviewDescription:
      'The Save and preview button is not shown on pages of this type. This only tidies the screen: a preview address that someone already has keeps working.',
    hideLinks: 'Hide links',
    hideLinksDescription:
      'The Links box on the Info tab is not shown on pages of this type. This only tidies the screen: the address of a page can still be seen elsewhere, for example in a link picker.',
    creationHeadline: 'Creation',
    creationMode: 'Allow this page',
    creationNone: 'Without restriction',
    creationOnceInCms: 'Once in the CMS',
    creationOnceUnderParent: 'Once under the same parent',
    creationOnceUnderAncestor: 'Once under an ancestor',
    creationBoundaries: 'Boundary document types',
    creationBoundariesDescription:
      'The nearest page of one of these types above the new page marks the part of the site in which only one is allowed.',
    notAvailableMandatory: 'Not available for a mandatory property.',
    notAvailableMandatoryWhen: "Not available for a property with a 'mandatory when' rule.",
    containersUnsupported: 'Tabs and groups could not be hidden on this Umbraco version.',
    userGroupUnknown: '{0} (unknown)',
    userGroupsLoadFailed: 'The user groups could not be loaded.',
    userGroupsHeadline: 'User groups',
    hideForGroups: 'Hide for user groups',
    readOnlyForGroups: 'Read-only for user groups',
    hideForGroupsDescription: 'Hiding tidies the screen. It does not protect the value.',
    readOnlyForGroupsDescription:
      'The property is shown and cannot be changed. This tidies the screen; it does not protect the value.',
    containersHeadline: 'Tabs and groups',
    containersNone: 'This document type has no tabs or groups of its own.',
    containerUnnamed: '(no name)',
    notAvailableMandatoryContainer: 'Not available: it holds a mandatory property.',
    notAvailableMandatoryWhenContainer: "Not available: it holds a property with a 'mandatory when' rule.",
    showWhenHeadline: 'Show only when',
    showWhenDescription:
      'The property is shown only while another property of this type has the value below. It keeps its value while hidden. This tidies the screen; it is not access control.',
    showWhenProperty: 'Property',
    showWhenNone: 'None',
    showWhenIs: 'Is',
    showWhenValue: 'Value',
    showWhenRemove: 'Remove',
    showWhenNoLongerOption: '{0} (no longer an option)',
    showWhenNotAvailable: '{0} (not available)',
    showWhenOn: 'is on',
    showWhenOff: 'is off',
    showWhenEquals: 'equals',
    showWhenNotEquals: 'does not equal',
    showWhenContains: 'contains',
    showWhenNotContains: 'does not contain',
    showWhenIsEmpty: 'is empty',
    showWhenIsNotEmpty: 'is not empty',
    showWhenIncomplete: 'This rule is not complete. Until it is, the rule that was set before stays.',
    showWhenIncompleteNew: 'This rule is not complete, so nothing is set yet.',
    showWhenStale:
      'This rule no longer fits the property it depends on, so it is ignored. Change or remove it: until then the rules of this document type cannot be saved.',
    mandatoryWhenHeadline: 'Mandatory when',
    mandatoryWhenDescription:
      'The property is mandatory while another property of this type has the value below: the page cannot be published while it is empty. A draft can always be saved. Nobody is exempt.',
    mandatoryWhenNotAvailable: 'Not available: the property is already mandatory.',
  },
} as UmbLocalizationDictionary;
