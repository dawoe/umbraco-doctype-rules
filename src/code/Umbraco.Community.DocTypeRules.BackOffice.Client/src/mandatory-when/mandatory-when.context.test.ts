import { beforeEach, describe, expect, it, onTestFinished, vi } from 'vitest';
import type { UmbContentTypeModel } from '@umbraco-cms/backoffice/content-type';
import { createObservablePart, UmbArrayState, UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import type { ApplyEffectiveRules } from '../effective/current-document-rules.js';
import type { EffectiveRules } from '../rules/types.js';
import { DocTypeRulesMandatoryWhenBlockContext, DocTypeRulesMandatoryWhenDocumentContext } from './mandatory-when.context.js';

// Checks the wiring to Umbraco against small stand-ins. Consumers are called as Umbraco does: only when a context is
// there, and with `undefined` when it goes.

const mocks = vi.hoisted(() => ({
  contexts: new Map<string, unknown>(),
  /** What a consumer is called with when its context comes or goes. */
  provide: new Map<string, (context: unknown) => void>(),
  /** The tokens the contexts are provided with. */
  provided: [] as string[],
  /** Called while Umbraco's part of a context is being destroyed. */
  whileDestroying: undefined as (() => void) | undefined,
}));

vi.mock('@umbraco-cms/backoffice/class-api', () => ({
  UmbContextBase: class {
    #consumers: Array<(context: unknown) => void> = [];
    #observers = new Map<unknown, { unsubscribe(): void }>();
    constructor(_host: unknown, token: { toString(): string }) {
      mocks.provided.push(String(token));
    }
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
      const whileDestroying = mocks.whileDestroying;
      mocks.whileDestroying = undefined;
      whileDestroying?.();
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
vi.mock('@umbraco-cms/backoffice/validation', () => ({}));

const PAGE_RULES = 'DocTypeRules.EffectiveRulesContext';
const BLOCK_RULES = 'DocTypeRules.BlockRulesContext';

/** The package's context with the rules. */
class FakeRulesContext {
  readonly callbacks = new Set<ApplyEffectiveRules>();
  onApply(callback: ApplyEffectiveRules) {
    this.callbacks.add(callback);
    return () => void this.callbacks.delete(callback);
  }
  run(target: FakeTarget) {
    this.callbacks.forEach((callback) => callback(rules, target as never));
  }
}

const rules: EffectiveRules = {
  documentTypeKey: 'type',
  document: {},
  properties: {
    buttonTextKey: {
      mandatoryWhen: [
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

/** A page or a part of a block whose toggle can be switched per language. */
class FakeTarget {
  readonly part: 'document' | 'content' | 'settings';
  readonly validation = undefined;
  readonly #on = new UmbArrayState<string | null>([], (culture) => culture);
  readonly #types = new UmbArrayState<Pick<UmbContentTypeModel, 'unique'>>(
    [{ unique: 'type', properties: [{ unique: 'buttonTextKey', alias: 'buttonText', validation: { mandatory: false } }] } as never],
    (type) => type.unique,
  );
  readonly structure = {
    contentTypes: this.#types.asObservable(),
    getContentTypes: () => this.#types.getValue(),
  };
  constructor(part: 'document' | 'content' | 'settings', on: Array<string | null> = []) {
    this.part = part;
    this.#on.setValue(on);
  }
  switchOn(culture: string | null) {
    this.#on.appendOne(culture);
  }
  getValue(alias: string, culture: string | null = null) {
    return alias === 'toggle' ? this.#on.getValue().includes(culture) : undefined;
  }
  observeValue(alias: string, culture: string | null = null) {
    return createObservablePart(this.#on.asObservable(), (on) => alias === 'toggle' && on.includes(culture));
  }
}

const provideDocument = (...cultures: string[]) => {
  const languages = new UmbArrayState<{ unique: string }>([], (language) => language.unique);
  languages.setValue(cultures.map((unique) => ({ unique })));
  mocks.contexts.set('document-workspace', { languages: languages.asObservable(), getUnique: () => 'page' });
  return languages;
};
const provideBlock = (culture: string | null = null, keys: { content?: string; settings?: string } = {}) => {
  const variantId = new UmbObjectState<{ culture: string | null } | undefined>({ culture });
  mocks.contexts.set('block-workspace', {
    variantId: variantId.asObservable(),
    content: { getUnique: () => keys.content },
    settings: { getUnique: () => keys.settings },
  });
  return variantId;
};

type MandatorySource = { mandatory: DocTypeRulesMandatoryWhenDocumentContext['mandatory'] };

const hear = (context: MandatorySource, datasetUnique: string | undefined, culture: string | null = null) => {
  const heard: boolean[] = [];
  context.mandatory(datasetUnique, 'buttonText', culture).subscribe((mandatory) => heard.push(mandatory));
  return heard;
};

beforeEach(() => {
  mocks.contexts.clear();
  mocks.provide.clear();
  mocks.provided = [];
});

describe.each([
  ['document', DocTypeRulesMandatoryWhenDocumentContext, PAGE_RULES, () => provideDocument('da'), 'document', 'page'],
  [
    'block',
    DocTypeRulesMandatoryWhenBlockContext,
    BLOCK_RULES,
    () => provideBlock('da', { content: 'content-key' }),
    'content',
    'content-key',
  ],
] as const)('mandatory when context of a %s', (_, Context, token, provideWorkspace, part, unique) => {
  it('is provided with the token both share', () => {
    new Context({} as never);

    expect(mocks.provided).toEqual(['DocTypeRules.MandatoryWhenContext']);
  });

  it('registers with the rules context, also when that arrives after a property asked', () => {
    provideWorkspace();
    const context = new Context({} as never);
    const heard = hear(context, unique, 'da');
    const rulesContext = new FakeRulesContext();

    mocks.provide.get(token)!(rulesContext);
    rulesContext.run(new FakeTarget(part, ['da']));

    expect(heard).toEqual([false, true]);
  });

  it('unregisters and takes everything back when the rules context goes or is replaced', () => {
    provideWorkspace();
    const first = new FakeRulesContext();
    const second = new FakeRulesContext();
    mocks.contexts.set(token, first);
    const context = new Context({} as never);
    const heard = hear(context, unique, 'da');
    first.run(new FakeTarget(part, ['da']));

    mocks.provide.get(token)!(second);
    expect([first.callbacks.size, second.callbacks.size]).toEqual([0, 1]);
    expect(heard).toEqual([false, true, false]);

    mocks.provide.get(token)!(undefined);
    expect(second.callbacks.size).toBe(0);
  });

  it('unregisters in destroy and follows nothing after it', () => {
    provideWorkspace();
    const rulesContext = new FakeRulesContext();
    mocks.contexts.set(token, rulesContext);
    const context = new Context({} as never);
    const heard = hear(context, unique, 'da');
    const target = new FakeTarget(part);
    rulesContext.run(target);

    expect(() => context.destroy()).not.toThrow();
    target.switchOn('da');

    expect(rulesContext.callbacks.size).toBe(0);
    expect(heard).toEqual([false]);
  });

  // Umbraco does so when a condition of the context turns bad because of the first one. On 17.9 a state throws when it
  // is set after it was destroyed; that of 17.0.2, which runs here, does not.
  it('can be destroyed again while it is being destroyed', () => {
    const { setValue } = UmbObjectState.prototype;
    const state = vi.spyOn(UmbObjectState.prototype, 'setValue').mockImplementation(function (
      this: UmbObjectState<unknown>,
      value: unknown,
    ) {
      if (!(this as unknown as { _subject?: unknown })._subject) {
        throw new Error('_subject is undefined');
      }
      setValue.call(this, value);
    });
    onTestFinished(() => state.mockRestore());
    provideWorkspace();
    const rulesContext = new FakeRulesContext();
    mocks.contexts.set(token, rulesContext);
    const context = new Context({} as never);
    rulesContext.run(new FakeTarget(part, ['da']));
    const again = vi.fn(() => context.destroy());
    mocks.whileDestroying = again;

    expect(() => context.destroy()).not.toThrow();

    expect(again).toHaveBeenCalledOnce();
  });

  it('answers no for a property of something else, such as a data set inside a property', () => {
    provideWorkspace();
    const rulesContext = new FakeRulesContext();
    mocks.contexts.set(token, rulesContext);
    const context = new Context({} as never);
    rulesContext.run(new FakeTarget(part, ['da']));

    expect(hear(context, unique, 'da')).toEqual([true]);
    expect(hear(context, 'other', 'da')).toEqual([false]);
    expect(hear(context, undefined, 'da')).toEqual([false]);
  });
});

describe('mandatory when languages', () => {
  it('a page decides for all its languages, also when they load after the rules', () => {
    const languages = provideDocument();
    const rulesContext = new FakeRulesContext();
    mocks.contexts.set(PAGE_RULES, rulesContext);
    const context = new DocTypeRulesMandatoryWhenDocumentContext({} as never);
    const danish = hear(context, 'page', 'da');
    const english = hear(context, 'page', 'en-US');
    rulesContext.run(new FakeTarget('document', ['da']));

    languages.setValue([{ unique: 'en-US' }, { unique: 'da' }]);

    expect([danish, english]).toEqual([[false, true], [false]]);
  });

  it('a block reads its own language, and none when it is invariant', () => {
    const variantId = provideBlock(null, { content: 'content-key' });
    const rulesContext = new FakeRulesContext();
    mocks.contexts.set(BLOCK_RULES, rulesContext);
    const context = new DocTypeRulesMandatoryWhenBlockContext({} as never);
    const heard = hear(context, 'content-key');
    rulesContext.run(new FakeTarget('content', ['da']));

    variantId.setValue({ culture: 'da' });
    variantId.setValue({ culture: 'nl' });

    expect(heard).toEqual([false, true, false]);
  });
});

it('keeps the content and the settings of a block apart by the data set', () => {
  provideBlock('da', { content: 'content-key', settings: 'settings-key' });
  const rulesContext = new FakeRulesContext();
  mocks.contexts.set(BLOCK_RULES, rulesContext);
  const context = new DocTypeRulesMandatoryWhenBlockContext({} as never);
  rulesContext.run(new FakeTarget('content'));
  rulesContext.run(new FakeTarget('settings', ['da']));

  expect(hear(context, 'content-key')).toEqual([false]);
  expect(hear(context, 'settings-key')).toEqual([true]);
});
