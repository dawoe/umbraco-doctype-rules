import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { ApplyEffectiveRules } from '../effective/current-document-rules.js';
import type { EffectiveRules } from '../rules/types.js';
import { GroupRulesBlockContext, GroupRulesDocumentContext } from './group-rules.context.js';

// Checks the wiring to Umbraco against small stand-ins. Consumers are called as Umbraco does: only when a context is
// there, and with `undefined` when it goes.

const mocks = vi.hoisted(() => ({
  contexts: new Map<string, unknown>(),
  /** What a consumer is called with when its context comes or goes. */
  provide: new Map<string, (context: unknown) => void>(),
}));

vi.mock('@umbraco-cms/backoffice/class-api', () => ({
  UmbControllerBase: class {
    #consumers: Array<(context: unknown) => void> = [];
    consumeContext(token: { toString(): string }, callback: (context: unknown) => void) {
      this.#consumers.push(callback);
      mocks.provide.set(String(token), callback);
      const context = mocks.contexts.get(String(token));
      if (context) {
        callback(context);
      }
    }
    destroy() {
      this.#consumers.forEach((callback) => callback(undefined));
    }
  },
}));
vi.mock('@umbraco-cms/backoffice/context-api', () => ({
  UmbContextToken: class {
    #alias: string;
    constructor(alias: string) {
      this.#alias = alias;
    }
    toString = () => this.#alias;
  },
}));
vi.mock('@umbraco-cms/backoffice/localization-api', () => ({
  UmbLocalizationController: class {
    term = (key: string) => `localised ${key}`;
  },
}));
vi.mock('@umbraco-cms/backoffice/notification', () => ({ UMB_NOTIFICATION_CONTEXT: 'notifications' }));

const rules: EffectiveRules = {
  documentTypeKey: 'type',
  document: {},
  properties: { p: { hidden: true } },
  containers: { tab: { hidden: true } },
};

const target = () => ({ applier: { set: vi.fn(), removeContainers: vi.fn() } });

/** An effective rules context that keeps the one callback. */
const source = () => {
  const unregister = vi.fn();
  let callback: ApplyEffectiveRules | undefined;
  const onApply = vi.fn((given: ApplyEffectiveRules) => {
    callback = given;
    return unregister;
  });

  return { onApply, unregister, apply: (given: EffectiveRules | undefined, to: object) => callback!(given, to as never) };
};

describe.each([
  ['document', GroupRulesDocumentContext, 'DocTypeRules.EffectiveRulesContext'],
  ['block', GroupRulesBlockContext, 'DocTypeRules.BlockRulesContext'],
])('group rules context of a %s', (_, Context, alias) => {
  beforeEach(() => {
    mocks.contexts.clear();
    mocks.provide.clear();
    const values = new Map<string, string>();
    vi.stubGlobal('sessionStorage', {
      getItem: (key: string) => values.get(key) ?? null,
      setItem: (key: string, value: string) => void values.set(key, value),
    });
  });

  afterEach(() => void vi.unstubAllGlobals());

  it('registers when the context arrives', () => {
    new Context({} as never);
    const context = source();

    mocks.provide.get(alias)!(context);

    expect(context.onApply).toHaveBeenCalledTimes(1);
  });

  it('applies the rules to the target of the callback, and takes them away without rules', () => {
    const context = source();
    mocks.contexts.set(alias, context);
    new Context({} as never);
    const first = target();
    const second = target();

    context.apply(rules, first);
    context.apply(undefined, second);

    expect(first.applier.set.mock.calls).toEqual([['Groups', [{ propertyKey: 'p', view: false }]]]);
    expect(first.applier.removeContainers.mock.calls).toEqual([['Groups', ['tab'], expect.anything()]]);
    expect(second.applier.set.mock.calls).toEqual([['Groups', []]]);
    expect(second.applier.removeContainers.mock.calls).toEqual([['Groups', [], expect.anything()]]);
  });

  it('warns once that this Umbraco version cannot hide tabs and groups', () => {
    const peek = vi.fn();
    const context = source();
    mocks.contexts.set('notifications', { peek });
    mocks.contexts.set(alias, context);
    new Context({} as never);
    const given = target();
    context.apply(rules, given);
    context.apply(rules, given);

    for (const [, , options] of given.applier.removeContainers.mock.calls) {
      options.onUnsupported();
    }

    expect(peek.mock.calls).toEqual([['warning', { data: { message: 'localised docTypeRules_containersUnsupported' } }]]);
  });

  it('unregisters when the context goes and on destroy', () => {
    const first = source();
    const second = source();
    mocks.contexts.set(alias, first);
    const feature = new Context({} as never);

    mocks.provide.get(alias)!(second);
    expect(first.unregister).toHaveBeenCalled();
    expect(second.unregister).not.toHaveBeenCalled();

    feature.destroy();
    expect(second.unregister).toHaveBeenCalledTimes(1);
  });
});
