import { describe, expect, it, vi } from 'vitest';
import { manifests } from './manifests.js';
import { DocTypeRulesShowWhenBlockContext, DocTypeRulesShowWhenDocumentContext } from './show-when.context.js';

// The manifests hold these classes themselves, and their Umbraco modules do not load here.
vi.mock('./show-when.context.js', () => ({
  DocTypeRulesShowWhenBlockContext: class {},
  DocTypeRulesShowWhenDocumentContext: class {},
}));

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

  it.each([
    ['Document', 'Umb.Workspace.Document', DocTypeRulesShowWhenDocumentContext],
    ['Block', 'Umb.Workspace.Block', DocTypeRulesShowWhenBlockContext],
  ])('registers the context of the %s workspace with the class itself', (name, match, context) => {
    const manifest = manifests.find(({ alias }) => alias === `DocTypeRules.WorkspaceContext.ShowWhen.${name}`);

    expect(manifest).toMatchObject({
      type: 'workspaceContext',
      conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match }],
    });
    // Not a function that imports it: a lazy context registers after the rules arrived, and properties flash.
    expect((manifest as { api?: unknown }).api).toBe(context);
  });
});
