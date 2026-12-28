import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbArrayState, UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import type { ApplyEffectiveRules } from '../effective/current-document-rules.js';
import type { EffectiveRules } from '../rules/types.js';
import { DocTypeRulesShowWhenBlockContext, DocTypeRulesShowWhenDocumentContext } from './show-when.context.js';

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
    #observers = new Map<unknown, { unsubscribe(): void }>();
    consumeContext(token: { toString(): string }, callback: (context: unknown) => void) {
      this.#consumers.push(callback);
      mocks.provide.set(String(token), callback);
      const context = mocks.contexts.get(String(token));
      if (context) {
        callback(context);
      }
    }
    observe(
      source: { subscribe(callback: (value: unknown) => void): { unsubscribe(): void } } | undefined,
      callback: (value: unknown) => void,
      alias: unknown,
    ) {
      const previous = this.#observers.get(alias);
      this.#observers.delete(alias);
      if (source) {
        this.#observers.set(alias, source.subscribe(callback));
      } else {
        callback(undefined);
      }
      previous?.unsubscribe();
    }
    destroy() {
      this.#consumers.forEach((callback) => callback(undefined));
      this.#observers.forEach((observer) => observer.unsubscribe());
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
vi.mock('@umbraco-cms/backoffice/block', () => ({ UMB_BLOCK_WORKSPACE_CONTEXT: 'block-workspace' }));
vi.mock('@umbraco-cms/backoffice/document', () => ({ UMB_DOCUMENT_WORKSPACE_CONTEXT: 'document-workspace' }));

const PAGE_RULES = 'DocTypeRules.EffectiveRulesContext';
const BLOCK_RULES = 'DocTypeRules.BlockRulesContext';

/** The package's context with the rules. */
class FakeRulesContext {
  readonly callbacks = new Set<ApplyEffectiveRules>();
  onApply(callback: ApplyEffectiveRules) {
    this.callbacks.add(callback);
    return () => void this.callbacks.delete(callback);
  }
}

const rules: EffectiveRules = {
  documentTypeKey: 'type',
  document: {},
  properties: {
    summary: {
      showWhen: [
        {
          triggerAlias: 'toggle',
          kind: 'boolean',
          comparison: 'equals',
          value: 'true',
          variesByCulture: true,
          triggerVariesByCulture: true,
        },
      ],
    },
  },
  containers: {},
};

/** A target whose toggle is on in Danish only. `change` tells its observers that something changed. */
const targetOf = (part: 'document' | 'content') => {
  const set = vi.fn();
  const changes = new UmbObjectState(0);
  const getValue = (_alias: string, culture?: string | null) => culture === 'da';
  const target = {
    part,
    applier: { set },
    getValue,
    observeValue: () => changes.asObservable(),
  };

  return { set, target: target as never, change: () => changes.setValue(changes.getValue() + 1) };
};

/** The workspace each context reads its languages from, and a change of those. */
const documentWorkspace = () => {
  const languages = new UmbArrayState<{ unique: string }>([], (language) => language.unique);
  mocks.contexts.set('document-workspace', { languages: languages.asObservable() });
  return () => languages.setValue([{ unique: 'nl' }]);
};
const blockWorkspace = () => {
  const variantId = new UmbObjectState<{ culture: string | null } | undefined>(undefined);
  mocks.contexts.set('block-workspace', { variantId: variantId.asObservable() });
  return () => variantId.setValue({ culture: 'nl' });
};

const run = (context: FakeRulesContext, target: never) => context.callbacks.forEach((callback) => callback(rules, target));

describe.each([
  ['document', DocTypeRulesShowWhenDocumentContext, PAGE_RULES, documentWorkspace, 'document'],
  ['block', DocTypeRulesShowWhenBlockContext, BLOCK_RULES, blockWorkspace, 'content'],
] as const)('show when context of a %s', (_, Context, token, provideWorkspace, part) => {
  beforeEach(() => {
    mocks.contexts.clear();
    mocks.provide.clear();
  });

  it('registers with the rules context, also when that arrives later', () => {
    new Context({} as never);
    const rulesContext = new FakeRulesContext();

    mocks.provide.get(token)!(rulesContext);

    expect(rulesContext.callbacks.size).toBe(1);
  });

  it('unregisters when the rules context goes or is replaced, and leaves its targets alone', () => {
    const first = new FakeRulesContext();
    const second = new FakeRulesContext();
    const changeLanguage = provideWorkspace();
    mocks.contexts.set(token, first);
    new Context({} as never);
    const { set, target, change } = targetOf(part);
    run(first, target);
    set.mockClear();

    mocks.provide.get(token)!(second);
    changeLanguage();
    change();
    expect([first.callbacks.size, second.callbacks.size]).toEqual([0, 1]);
    expect(set).not.toHaveBeenCalled();

    mocks.provide.get(token)!(undefined);
    expect(second.callbacks.size).toBe(0);
  });

  it('unregisters in destroy, and calls no set in it or after it', () => {
    const rulesContext = new FakeRulesContext();
    const changeLanguage = provideWorkspace();
    mocks.contexts.set(token, rulesContext);
    const context = new Context({} as never);
    const { set, target, change } = targetOf(part);
    // With a language, so that a page has a value to follow too.
    changeLanguage();
    run(rulesContext, target);
    set.mockClear();
    change();
    expect(set, 'it follows the trigger until then').toHaveBeenCalledTimes(1);
    set.mockClear();

    expect(() => context.destroy()).not.toThrow();
    change();

    expect(rulesContext.callbacks.size).toBe(0);
    expect(set).not.toHaveBeenCalled();
  });
});

describe('show when languages', () => {
  beforeEach(() => {
    mocks.contexts.clear();
    mocks.provide.clear();
  });

  it('a page decides for all its languages, also when they load after the rules', () => {
    const languages = new UmbArrayState<{ unique: string }>([], (language) => language.unique);
    const rulesContext = new FakeRulesContext();
    mocks.contexts.set('document-workspace', { languages: languages.asObservable() });
    mocks.contexts.set(PAGE_RULES, rulesContext);
    new DocTypeRulesShowWhenDocumentContext({} as never);
    const { set, target } = targetOf('document');

    run(rulesContext, target);
    expect(set).toHaveBeenLastCalledWith('ShowWhen', []);
    languages.setValue([{ unique: 'en-US' }, { unique: 'da' }]);

    expect(set).toHaveBeenLastCalledWith('ShowWhen', [{ propertyKey: 'summary', culture: 'en-US', view: false }]);
  });

  it('a block reads its own language, and none when it is invariant', () => {
    const variantId = new UmbObjectState<{ culture: string | null } | undefined>(undefined);
    const rulesContext = new FakeRulesContext();
    mocks.contexts.set('block-workspace', { variantId: variantId.asObservable() });
    mocks.contexts.set(BLOCK_RULES, rulesContext);
    new DocTypeRulesShowWhenBlockContext({} as never);
    const { set, target } = targetOf('content');
    const hidden = [{ propertyKey: 'summary', view: false }];

    run(rulesContext, target);
    expect(set).toHaveBeenLastCalledWith('ShowWhen', hidden);
    variantId.setValue({ culture: 'da' });
    expect(set).toHaveBeenLastCalledWith('ShowWhen', []);
    variantId.setValue({ culture: null });
    expect(set).toHaveBeenLastCalledWith('ShowWhen', hidden);
  });

  it('decides nothing when the workspace goes: its guards go too', () => {
    const variantId = new UmbObjectState({ culture: 'da' });
    const rulesContext = new FakeRulesContext();
    mocks.contexts.set('block-workspace', { variantId: variantId.asObservable() });
    mocks.contexts.set(BLOCK_RULES, rulesContext);
    new DocTypeRulesShowWhenBlockContext({} as never);
    const { set, target } = targetOf('content');
    run(rulesContext, target);
    set.mockClear();

    mocks.provide.get('block-workspace')!(undefined);

    expect(set).not.toHaveBeenCalled();
  });
});
