import { describe, expect, it, vi } from 'vitest';
import { manifests as allManifests } from '../manifests.js';
import { DocTypeRulesMandatoryWhenBlockContext, DocTypeRulesMandatoryWhenDocumentContext } from './mandatory-when.context.js';
import { manifests } from './manifests.js';

// The manifests hold these classes themselves, and their Umbraco modules do not load here.
vi.mock('../effective/block-rules.context.js', () => ({ DocTypeRulesBlockRulesContext: class {} }));
vi.mock('../effective/effective-rules.context.js', () => ({ DocTypeRulesEffectiveRulesContext: class {} }));
vi.mock('../groups/group-rules.context.js', () => ({ GroupRulesDocumentContext: class {}, GroupRulesBlockContext: class {} }));
vi.mock('../show-when/show-when.context.js', () => ({ DocTypeRulesShowWhenBlockContext: class {}, DocTypeRulesShowWhenDocumentContext: class {} }));
vi.mock('./mandatory-when.context.js', () => ({ DocTypeRulesMandatoryWhenBlockContext: class {}, DocTypeRulesMandatoryWhenDocumentContext: class {} }));

describe('mandatory when manifests', () => {
  it('adds the "Mandatory when" control to the property settings, below "Show only when", with a lazy element', () => {
    const manifest = manifests.find(({ alias }) => alias === 'DocTypeRules.PropertyEditor.MandatoryWhen');

    expect(manifest).toMatchObject({ type: 'docTypeRulesPropertyEditor', weight: 150 });
    expect((manifest as { element?: unknown }).element).toBeTypeOf('function');
    expect(allManifests).toContain(manifest);
  });

  it.each([
    ['Document', 'Umb.Workspace.Document', DocTypeRulesMandatoryWhenDocumentContext],
    ['Block', 'Umb.Workspace.Block', DocTypeRulesMandatoryWhenBlockContext],
  ])('registers the context of the %s workspace with the class itself', (name, match, context) => {
    const manifest = manifests.find(({ alias }) => alias === `DocTypeRules.WorkspaceContext.MandatoryWhen.${name}`);

    expect(manifest).toMatchObject({
      type: 'workspaceContext',
      conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match }],
    });
    // Not a function that imports it: a lazy context registers after the rules arrived, and markers appear late.
    expect((manifest as { api?: unknown }).api).toBe(context);
  });
});
