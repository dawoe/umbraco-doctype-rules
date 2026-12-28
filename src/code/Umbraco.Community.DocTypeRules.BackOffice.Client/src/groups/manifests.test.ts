import { describe, expect, it, vi } from 'vitest';
import { manifests as allManifests } from '../manifests.js';
import { GroupRulesBlockContext, GroupRulesDocumentContext } from './group-rules.context.js';
import { manifests } from './manifests.js';

// The manifests hold these classes themselves, and their Umbraco modules do not load here.
vi.mock('./group-rules.context.js', () => ({
  GroupRulesDocumentContext: class GroupRulesDocumentContext {},
  GroupRulesBlockContext: class GroupRulesBlockContext {},
}));
vi.mock('../show-when/show-when.context.js', () => ({ DocTypeRulesShowWhenBlockContext: class {}, DocTypeRulesShowWhenDocumentContext: class {} }));
vi.mock('../mandatory-when/mandatory-when.context.js', () => ({ DocTypeRulesMandatoryWhenBlockContext: class {}, DocTypeRulesMandatoryWhenDocumentContext: class {} }));
vi.mock('../effective/block-rules.context.js', () => ({ DocTypeRulesBlockRulesContext: class {} }));
vi.mock('../effective/effective-rules.context.js', () => ({ DocTypeRulesEffectiveRulesContext: class {} }));

describe('group rules manifests', () => {
  it.each([
    ['Document', GroupRulesDocumentContext],
    ['Block', GroupRulesBlockContext],
  ])('registers the %s workspace context with the class itself', (workspace, api) => {
    const manifest = manifests.find(({ alias }) => alias === `DocTypeRules.WorkspaceContext.GroupRules.${workspace}`);

    expect(manifest).toMatchObject({
      type: 'workspaceContext',
      conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: `Umb.Workspace.${workspace}` }],
    });
    // Not a function that imports it: a lazy context arrives after the rules, and hidden properties flash.
    expect((manifest as { api?: unknown }).api).toBe(api);
    expect(allManifests).toContain(manifest);
  });

  it('registers the user group control of the property settings with a lazy element', () => {
    const manifest = manifests.find(({ alias }) => alias === 'DocTypeRules.PropertyEditor.UserGroups');

    expect(manifest).toMatchObject({ type: 'docTypeRulesPropertyEditor', weight: 200 });
    expect((manifest as { element?: unknown }).element).toBeTypeOf('function');
    expect(allManifests).toContain(manifest);
  });

  it('registers the tabs and groups control for element types too, with a lazy element', () => {
    const manifest = manifests.find(({ alias }) => alias === 'DocTypeRules.DocumentEditor.Containers');

    expect(manifest).toMatchObject({ type: 'docTypeRulesDocumentEditor', weight: 50, meta: { forElementTypes: true } });
    expect((manifest as { element?: unknown }).element).toBeTypeOf('function');
    expect(allManifests).toContain(manifest);
  });
});
