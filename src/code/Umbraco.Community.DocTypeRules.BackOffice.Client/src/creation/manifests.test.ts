import { describe, expect, it } from 'vitest';
import { manifests } from './manifests.js';

describe('creation manifests', () => {
  it('adds the creation control to the Rules tab of a document type, below the other controls', () => {
    expect(manifests).toContainEqual(
      expect.objectContaining({
        type: 'docTypeRulesDocumentEditor',
        alias: 'DocTypeRules.DocumentEditor.Creation',
        weight: 50,
      }),
    );
  });
});
