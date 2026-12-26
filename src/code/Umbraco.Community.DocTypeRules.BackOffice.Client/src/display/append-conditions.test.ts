import { describe, expect, it, vi } from 'vitest';
import { appendDisplayConditions } from './append-conditions.js';

describe('appendDisplayConditions', () => {
  it('appends_one_condition_per_extension_with_its_own_config_object', () => {
    const appendCondition = vi.fn();

    appendDisplayConditions({ appendCondition });

    const alias = 'DocTypeRules.Condition.NotHiddenByRules';
    expect(appendCondition.mock.calls).toEqual([
      ['Umb.WorkspaceAction.Document.SaveAndPreview', { alias, rule: 'preview' }],
      ['Umb.WorkspaceInfoApp.Document.Links', { alias, rule: 'links' }],
    ]);
    // Umbraco keys the condition controllers on the config object.
    expect(new Set(appendCondition.mock.calls.map(([, config]) => config)).size).toBe(2);
  });
});
