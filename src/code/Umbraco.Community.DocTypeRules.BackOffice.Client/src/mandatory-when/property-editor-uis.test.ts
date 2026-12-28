import { describe, expect, it, vi } from 'vitest';
import { UmbArrayState } from '@umbraco-cms/backoffice/observable-api';
import { DocTypeRulesMandatoryWhenPropertyContext } from './mandatory-when-property.context.js';
import { registerForPropertyEditorUis } from './property-editor-uis.js';

// The manifest holds the class itself, and its Umbraco modules do not load here.
vi.mock('./mandatory-when-property.context.js', () => ({ DocTypeRulesMandatoryWhenPropertyContext: class {} }));

const ALIAS = 'DocTypeRules.PropertyContext.MandatoryWhen';

type FakeManifest = { type: string; alias: string; weight?: number; forPropertyEditorUis?: string[] };

const setup = (...aliases: string[]) => {
  const uis = new UmbArrayState<FakeManifest>([], (manifest) => manifest.alias);
  const add = (alias: string, weight = 0) => uis.appendOne({ type: 'propertyEditorUi', alias, weight });
  aliases.forEach((alias) => add(alias));
  const registered: FakeManifest[] = [];
  const registry = {
    byType: vi.fn(() => uis.asObservable()),
    register: vi.fn((manifest: FakeManifest) => void registered.push(manifest)),
    unregister: vi.fn((alias: string) => {
      const index = registered.findIndex((manifest) => manifest.alias === alias);
      if (index >= 0) {
        registered.splice(index, 1);
      }
    }),
  };
  registerForPropertyEditorUis(registry as never);

  return { add, registry, registered };
};

const settle = () => new Promise<void>((resolve) => queueMicrotask(resolve));

describe('registering for every property editor', () => {
  it('registers at once with the aliases known then, and with the class itself', () => {
    const { registry, registered } = setup('Umb.Text', 'Umb.Number');

    expect(registry.byType).toHaveBeenCalledWith('propertyEditorUi');
    expect(registered).toEqual([
      expect.objectContaining({
        type: 'propertyContext',
        alias: ALIAS,
        api: DocTypeRulesMandatoryWhenPropertyContext,
        forPropertyEditorUis: ['Umb.Number', 'Umb.Text'],
      }),
    ]);
  });

  it('registers again, once, when editors are added, and not while the registry is telling about them', async () => {
    const { add, registry, registered } = setup('Umb.Text');

    add('My.Editor');
    add('My.Other');
    expect(registry.register).toHaveBeenCalledTimes(1);
    await settle();

    expect(registry.register).toHaveBeenCalledTimes(2);
    expect(registered.map(({ forPropertyEditorUis }) => forPropertyEditorUis)).toEqual([
      ['My.Editor', 'My.Other', 'Umb.Text'],
    ]);
  });

  it('does not register again for the same editors', async () => {
    const { add, registry } = setup('Umb.Text', 'Umb.Number');

    add('Umb.Text', 10);
    await settle();

    expect(registry.register).toHaveBeenCalledTimes(1);
  });
});
