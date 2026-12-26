import { describe, expect, it, vi } from 'vitest';
import { onInit } from './entry.js';
import en from './localization/en.js';
import { manifests } from './manifests.js';

describe('entry point', () => {
  it('registers every package manifest on init', () => {
    const registerMany = vi.fn();

    onInit({} as never, { registerMany } as never);

    expect(registerMany).toHaveBeenCalledWith(manifests);
  });

  it('gives every manifest an alias that starts with DocTypeRules.', () => {
    expect(manifests.every((m) => m.alias.startsWith('DocTypeRules.'))).toBe(true);
  });

  it('registers the protection control', () => {
    expect(manifests).toContainEqual(expect.objectContaining({ alias: 'DocTypeRules.DocumentEditor.Protection' }));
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
    ]);
  });
});
