import { describe, expect, it } from 'vitest';
import { manifests } from './manifests.js';

describe('protection manifests', () => {
  it('adds the protection control to the Rules tab of a document type', () => {
    expect(manifests).toContainEqual(
      expect.objectContaining({ type: 'docTypeRulesDocumentEditor', alias: 'DocTypeRules.DocumentEditor.Protection' }),
    );
  });

  it('registers the condition and the context that hide the actions on protected pages', () => {
    expect(manifests).toContainEqual(
      expect.objectContaining({ type: 'condition', alias: 'DocTypeRules.Condition.DocumentNotProtected' }),
    );
    expect(manifests).toContainEqual(
      expect.objectContaining({ type: 'globalContext', alias: 'DocTypeRules.GlobalContext.ProtectionRules' }),
    );
  });
});
