import { describe, expect, it } from 'vitest';
import { manifests } from './manifests.js';

describe('show when manifests', () => {
  it('adds the "Show only when" control to the Rules tab of the property settings', () => {
    expect(manifests).toContainEqual(
      expect.objectContaining({
        type: 'docTypeRulesPropertyEditor',
        alias: 'DocTypeRules.PropertyEditor.ShowWhen',
        weight: 200,
      }),
    );
  });
});
