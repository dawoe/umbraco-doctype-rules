import { describe, expect, it } from 'vitest';
import { manifests } from './manifests.js';

describe('display manifests', () => {
  it('adds the display control to the Rules tab of a document type', () => {
    expect(manifests).toContainEqual(
      expect.objectContaining({ type: 'docTypeRulesDocumentEditor', alias: 'DocTypeRules.DocumentEditor.Display' }),
    );
  });

  it('registers the condition that hides the preview button and the links box', () => {
    expect(manifests).toContainEqual(
      expect.objectContaining({ type: 'condition', alias: 'DocTypeRules.Condition.NotHiddenByRules' }),
    );
  });
});
