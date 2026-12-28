import { describe, expect, it, vi } from 'vitest';
import { onInit } from './entry.js';
import en from './localization/en.js';
import { registerForPropertyEditorUis } from './mandatory-when/property-editor-uis.js';
import { manifests } from './manifests.js';

// The manifests hold these classes themselves, and their Umbraco modules do not load here.
vi.mock('./effective/block-rules.context.js', () => ({ DocTypeRulesBlockRulesContext: class {} }));
vi.mock('./effective/effective-rules.context.js', () => ({ DocTypeRulesEffectiveRulesContext: class {} }));
vi.mock('./groups/group-rules.context.js', () => ({ GroupRulesDocumentContext: class {}, GroupRulesBlockContext: class {} }));
vi.mock('./show-when/show-when.context.js', () => ({ DocTypeRulesShowWhenBlockContext: class {}, DocTypeRulesShowWhenDocumentContext: class {} }));
vi.mock('./mandatory-when/mandatory-when.context.js', () => ({ DocTypeRulesMandatoryWhenBlockContext: class {}, DocTypeRulesMandatoryWhenDocumentContext: class {} }));
vi.mock('./mandatory-when/property-editor-uis.js', () => ({ registerForPropertyEditorUis: vi.fn() }));

describe('entry point', () => {
  it('registers every package manifest on init', () => {
    const registerMany = vi.fn();

    onInit({} as never, { registerMany, appendCondition: vi.fn() } as never);

    expect(registerMany).toHaveBeenCalledWith(manifests);
  });

  it('appends the protection conditions after registering the manifests', () => {
    const registerMany = vi.fn();
    const appendCondition = vi.fn();

    onInit({} as never, { registerMany, appendCondition } as never);

    expect(appendCondition).toHaveBeenCalledWith('Umb.EntityAction.Document.Unpublish', {
      alias: 'DocTypeRules.Condition.DocumentNotProtected',
      rule: 'unpublish',
    });
    // The condition is registered first: an extension with an unknown condition stays hidden.
    expect(registerMany.mock.invocationCallOrder[0]).toBeLessThan(appendCondition.mock.invocationCallOrder[0]);
  });

  it('appends the display conditions after registering the manifests', () => {
    const registerMany = vi.fn();
    const appendCondition = vi.fn();

    onInit({} as never, { registerMany, appendCondition } as never);

    expect(appendCondition).toHaveBeenCalledWith('Umb.WorkspaceInfoApp.Document.Links', {
      alias: 'DocTypeRules.Condition.NotHiddenByRules',
      rule: 'links',
    });
    const call = appendCondition.mock.calls.findIndex(([alias]) => alias === 'Umb.WorkspaceInfoApp.Document.Links');
    expect(registerMany.mock.invocationCallOrder[0]).toBeLessThan(appendCondition.mock.invocationCallOrder[call]);
  });

  it('registers the context that marks a mandatory property, for the property editors in the registry', () => {
    const registry = { registerMany: vi.fn(), appendCondition: vi.fn() } as never;

    onInit({} as never, registry);

    expect(registerForPropertyEditorUis).toHaveBeenLastCalledWith(registry);
  });

  it('gives every manifest an alias that starts with DocTypeRules.', () => {
    expect(manifests.every((m) => m.alias.startsWith('DocTypeRules.'))).toBe(true);
  });

  it('registers the protection control', () => {
    expect(manifests).toContainEqual(expect.objectContaining({ alias: 'DocTypeRules.DocumentEditor.Protection' }));
  });

  it('registers the display control', () => {
    expect(manifests).toContainEqual(expect.objectContaining({ alias: 'DocTypeRules.DocumentEditor.Display' }));
  });

  it('shows the protection control before the display control', () => {
    const weight = (alias: string) => (manifests.find((m) => m.alias === alias) as { weight?: number }).weight ?? 0;

    expect(weight('DocTypeRules.DocumentEditor.Protection')).toBeGreaterThan(weight('DocTypeRules.DocumentEditor.Display'));
  });

  it('registers the English texts', () => {
    expect(manifests).toContainEqual(expect.objectContaining({ type: 'localization', meta: { culture: 'en' } }));
    expect(Object.keys(en.docTypeRules)).toEqual([
      'rulesTab',
      'propertyRulesTab',
      'noRules',
      'loading',
      'elementType',
      'loadFailed',
      'namedDocumentType',
      'unnamedDocumentType',
      'saveFailed',
      'saveFailedAfterLeaving',
      'saveInvalid',
      'saveNotFound',
      'saveNotRecognised',
      'changedElsewhere',
      'reloadFailed',
      'protectionHeadline',
      'preventUnpublish',
      'preventUnpublishDescription',
      'preventDelete',
      'preventDeleteDescription',
      'displayHeadline',
      'hidePreview',
      'hidePreviewDescription',
      'hideLinks',
      'hideLinksDescription',
      'creationHeadline',
      'creationMode',
      'creationNone',
      'creationOnceInCms',
      'creationOnceUnderParent',
      'creationOnceUnderAncestor',
      'creationBoundaries',
      'creationBoundariesDescription',
      'notAvailableMandatory',
      'notAvailableMandatoryWhen',
      'containersUnsupported',
      'userGroupUnknown',
      'userGroupsLoadFailed',
      'userGroupsHeadline',
      'hideForGroups',
      'readOnlyForGroups',
      'hideForGroupsDescription',
      'readOnlyForGroupsDescription',
      'containersHeadline',
      'containersNone',
      'containerUnnamed',
      'notAvailableMandatoryContainer',
      'notAvailableMandatoryWhenContainer',
      'showWhenHeadline',
      'showWhenDescription',
      'showWhenProperty',
      'showWhenNone',
      'showWhenIs',
      'showWhenValue',
      'showWhenRemove',
      'showWhenNoLongerOption',
      'showWhenNotAvailable',
      'showWhenOn',
      'showWhenOff',
      'showWhenEquals',
      'showWhenNotEquals',
      'showWhenContains',
      'showWhenNotContains',
      'showWhenIsEmpty',
      'showWhenIsNotEmpty',
      'showWhenIncomplete',
      'showWhenIncompleteNew',
      'showWhenStale',
      'mandatoryWhenHeadline',
      'mandatoryWhenDescription',
      'mandatoryWhenNotAvailable',
    ]);
    expect(en.docTypeRules.notAvailableMandatory).toBe('Not available for a mandatory property.');
  });
});
