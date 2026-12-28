import { describe, expect, it, vi } from 'vitest';
import { manifests as allManifests } from '../manifests.js';
import { manifests } from './manifests.js';

// The manifests hold these classes themselves, and their Umbraco modules do not load here.
vi.mock('../effective/block-rules.context.js', () => ({ DocTypeRulesBlockRulesContext: class {} }));
vi.mock('../effective/effective-rules.context.js', () => ({ DocTypeRulesEffectiveRulesContext: class {} }));
vi.mock('../groups/group-rules.context.js', () => ({ GroupRulesDocumentContext: class {}, GroupRulesBlockContext: class {} }));
vi.mock('../show-when/show-when.context.js', () => ({ DocTypeRulesShowWhenBlockContext: class {}, DocTypeRulesShowWhenDocumentContext: class {} }));

describe('mandatory when manifests', () => {
  it('adds the "Mandatory when" control to the property settings, below "Show only when", with a lazy element', () => {
    const manifest = manifests.find(({ alias }) => alias === 'DocTypeRules.PropertyEditor.MandatoryWhen');

    expect(manifest).toMatchObject({ type: 'docTypeRulesPropertyEditor', weight: 150 });
    expect((manifest as { element?: unknown }).element).toBeTypeOf('function');
    expect(allManifests).toContain(manifest);
  });
});
