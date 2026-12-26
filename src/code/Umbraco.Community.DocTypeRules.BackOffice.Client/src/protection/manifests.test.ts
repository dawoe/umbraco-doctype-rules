import { describe, expect, it } from 'vitest';
import { manifests } from './manifests.js';

describe('protection manifests', () => {
  it('adds the protection control to the Rules tab of a document type', () => {
    expect(manifests).toContainEqual(
      expect.objectContaining({ type: 'docTypeRulesDocumentEditor', alias: 'DocTypeRules.DocumentEditor.Protection' }),
    );
  });
});
