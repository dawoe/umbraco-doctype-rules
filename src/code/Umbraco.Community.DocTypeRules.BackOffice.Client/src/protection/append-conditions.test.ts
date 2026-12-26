import { describe, expect, it, vi } from 'vitest';
import { appendProtectionConditions } from './append-conditions.js';

describe('appendProtectionConditions', () => {
  it('appends_one_condition_per_action_with_its_own_config_object', () => {
    const appendCondition = vi.fn();

    appendProtectionConditions({ appendCondition });

    const alias = 'DocTypeRules.Condition.DocumentNotProtected';
    expect(appendCondition.mock.calls).toEqual([
      ['Umb.EntityAction.Document.Unpublish', { alias, rule: 'unpublish' }],
      ['Umb.Document.WorkspaceActionMenuItem.Unpublish', { alias, rule: 'unpublish' }],
      ['Umb.EntityAction.Document.RecycleBin.Trash', { alias, rule: 'trash' }],
      ['Umb.EntityAction.Document.Delete', { alias, rule: 'delete' }],
    ]);
    // Umbraco keys the condition controllers on the config object.
    expect(new Set(appendCondition.mock.calls.map(([, config]) => config)).size).toBe(4);
  });
});
