import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbArrayState, UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import { manifests } from '../manifests.js';
import type { EffectiveRules } from '../rules/types.js';
import { UMB_DOCTYPE_BLOCK_RULES_CONTEXT } from './block-rules.context-token.js';
import { DocTypeRulesBlockRulesContext } from './block-rules.context.js';
import type { ApplyEffectiveRules } from './current-document-rules.js';

// Checks the wiring to Umbraco against small stand-ins. Consumers are called as Umbraco does: only when a context is
// there, and with `undefined` when it goes.

const mocks = vi.hoisted(() => ({
  contexts: new Map<string, unknown>(),
  /** What a consumer is called with when its context comes or goes. */
  provide: new Map<string, (context: unknown) => void>(),
}));

vi.mock('@umbraco-cms/backoffice/class-api', () => ({
  UmbContextBase: class {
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
      callback: ((value: unknown) => void) | undefined,
      alias: unknown,
    ) {
      const previous = this.#observers.get(alias);
      this.#observers.delete(alias);
      if (source) {
        this.#observers.set(alias, source.subscribe(callback!));
      } else {
        callback?.(undefined);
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
vi.mock('@umbraco-cms/backoffice/variant', () => ({ UmbVariantId: class {} }));
// The manifests hold this class itself, and its Umbraco modules do not load here.
vi.mock('./effective-rules.context.js', () => ({ DocTypeRulesEffectiveRulesContext: class {} }));
vi.mock('../groups/group-rules.context.js', () => ({ GroupRulesDocumentContext: class {}, GroupRulesBlockContext: class {} }));
vi.mock('../show-when/show-when.context.js', () => ({ DocTypeRulesShowWhenBlockContext: class {}, DocTypeRulesShowWhenDocumentContext: class {} }));
vi.mock('../mandatory-when/mandatory-when.context.js', () => ({ DocTypeRulesMandatoryWhenBlockContext: class {}, DocTypeRulesMandatoryWhenDocumentContext: class {} }));

const BLOCK = 'block-workspace';
const PAGE = 'DocTypeRules.EffectiveRulesContext';
const HOLD = 'DocTypeRules.BlockStructure';
const LOADING = 'DocTypeRules.Loading';

type Rule = { unique: string; permitted: boolean };

/** Like the guard manager of Umbraco 17.4, which throws when it is used after it was destroyed. */
class FakeGuard {
  #rules = new UmbArrayState<Rule>([], (rule) => rule.unique);

  addRule(rule: Rule) {
    this.#rules.appendOne(rule);
  }
  addRules(rules: Rule[]) {
    this.#rules.append(rules);
  }
  removeRule(unique: string) {
    this.#rules.removeOne(unique);
  }
  removeRules(uniques: string[]) {
    this.#rules.remove(uniques);
  }
  getRules() {
    return this.#rules.getValue();
  }
  destroy() {
    this.#rules = undefined as never;
  }
}

/** Umbraco's element manager of the content or the settings of a block. */
class FakeManager {
  #data = new UmbObjectState<{ contentTypeKey: string; values: [] } | undefined>(undefined);
  #load!: (value: boolean) => void;
  #loaded = new Promise<boolean>((resolve) => (this.#load = resolve));
  #types = new UmbArrayState<{ unique: string; properties: [] }>([], (type) => type.unique);
  contentTypeId = this.#data.asObservablePart((data) => data?.contentTypeKey);
  values = this.#data.asObservablePart((data) => data?.values);
  propertyViewGuard = new FakeGuard();
  propertyWriteGuard = new FakeGuard();
  validation = {};
  variantId = new UmbObjectState<object | undefined>(undefined).asObservable();
  structure = {
    contentTypes: this.#types.asObservable(),
    getContentTypes: () => this.#types.getValue(),
    updateProperty: async () => {},
    whenLoaded: () => this.#loaded,
  };

  getValues() {
    return this.#data.getValue()?.values;
  }
  setType(contentTypeKey: string) {
    this.#data.setValue({ contentTypeKey, values: [] });
  }
  loadStructure() {
    this.#load(true);
  }
  viewRules() {
    return this.propertyViewGuard.getRules().map((rule) => rule.unique);
  }
  destroy() {
    this.propertyViewGuard.destroy();
    this.propertyWriteGuard.destroy();
  }
}

const rulesOf = (key: string): EffectiveRules => ({ documentTypeKey: key, document: { of: key }, properties: {}, containers: {} });
/** Two tasks: the hold goes one task after the structure loaded. */
const settled = async () => {
  await new Promise((resolve) => setTimeout(resolve));
  await new Promise((resolve) => setTimeout(resolve));
};

const setup = ({ page = true } = {}) => {
  const answers = new Map<string, (rules: EffectiveRules | undefined) => void>();
  const forContentType = vi.fn(
    (unique: string) => new Promise<EffectiveRules | undefined>((resolve) => answers.set(unique, resolve)),
  );
  const workspace = { content: new FakeManager(), settings: new FakeManager() };
  mocks.contexts.set(BLOCK, workspace);
  if (page) {
    mocks.contexts.set(PAGE, { forContentType });
  }

  const context = new DocTypeRulesBlockRulesContext({} as never);
  const answer = async (unique: string) => {
    answers.get(unique)!(rulesOf(unique));
    await settled();
  };
  /** The rules a callback got, per part, without the calls that say there are none. */
  const applied = (callback: ReturnType<typeof vi.fn<ApplyEffectiveRules>>) =>
    callback.mock.calls.filter(([rules]) => rules).map(([rules, target]) => [target.part, rules!.documentTypeKey]);

  return { ...workspace, workspace, context, forContentType, answer, applied };
};

describe('block rules context', () => {
  beforeEach(() => {
    mocks.contexts.clear();
    mocks.provide.clear();
  });

  it('gives the callback the rules of the content element type and of the settings element type', async () => {
    const { context, content, settings, answer, applied } = setup();
    const callback = vi.fn<ApplyEffectiveRules>();
    context.onApply(callback);

    content.setType('element');
    settings.setType('settings-element');
    await answer('element');
    await answer('settings-element');

    expect(applied(callback)).toEqual([['content', 'element'], ['settings', 'settings-element']]);
    for (const manager of [content, settings]) {
      const target = callback.mock.calls.map(([, given]) => given).find(({ structure }) => structure === (manager.structure as unknown))!;
      expect(target.part).toBe(manager === content ? 'content' : 'settings');
      expect(target.propertyViewGuard).toBe(manager.propertyViewGuard);
      expect(target.propertyWriteGuard).toBe(manager.propertyWriteGuard);
      expect(target.validation).toBe(manager.validation);
    }
  });

  it('a block without settings only calls back for the content with rules', async () => {
    const { context, content, forContentType, answer, applied } = setup();
    const callback = vi.fn<ApplyEffectiveRules>();
    context.onApply(callback);

    content.setType('element');
    await answer('element');

    expect(applied(callback)).toEqual([['content', 'element']]);
    expect(forContentType.mock.calls).toEqual([['element']]);
  });

  it('drops an answer that arrives after the element type changed', async () => {
    const { context, content, answer, applied } = setup();
    const callback = vi.fn<ApplyEffectiveRules>();
    context.onApply(callback);
    content.setType('first');

    content.setType('second');
    await answer('first');
    expect(applied(callback)).toEqual([]);
    await answer('second');

    expect(applied(callback)).toEqual([['content', 'second']]);
  });

  it('drops an answer after destroy', async () => {
    const { context, content, settings, answer } = setup();
    const callback = vi.fn<ApplyEffectiveRules>();
    context.onApply(callback);
    content.setType('element');
    callback.mockClear();

    context.destroy();
    content.destroy();
    settings.destroy();
    content.loadStructure();
    await answer('element');

    expect(callback).not.toHaveBeenCalled();
  });

  it('holds each part until its own rules arrive', async () => {
    const { content, settings, answer } = setup();
    content.loadStructure();
    settings.loadStructure();
    await settled();

    content.setType('element');
    settings.setType('settings-element');
    expect([content.viewRules(), settings.viewRules()]).toEqual([[LOADING], [LOADING]]);

    await answer('settings-element');
    expect([content.viewRules(), settings.viewRules()]).toEqual([[LOADING], []]);
    await answer('element');
    expect(content.viewRules()).toEqual([]);
  });

  it('does nothing without an effective rules context above it', async () => {
    const { context, content, settings, forContentType } = setup({ page: false });
    const callback = vi.fn<ApplyEffectiveRules>();
    context.onApply(callback);

    content.setType('element');
    settings.setType('settings-element');
    // Only the hold of Umbraco's list, which has nothing to do with the rules.
    expect([content.viewRules(), settings.viewRules()]).toEqual([[HOLD], [HOLD]]);
    content.loadStructure();
    settings.loadStructure();
    await settled();

    expect([content.viewRules(), settings.viewRules()]).toEqual([[], []]);
    expect(forContentType).not.toHaveBeenCalled();
    expect(callback).not.toHaveBeenCalled();
  });

  it('starts when the effective rules context arrives later', async () => {
    const { context, content, answer, applied, forContentType } = setup({ page: false });
    const callback = vi.fn<ApplyEffectiveRules>();
    context.onApply(callback);
    content.setType('element');

    mocks.provide.get(PAGE)!({ forContentType });
    await answer('element');

    expect(applied(callback)).toEqual([['content', 'element']]);
  });

  it('a callback registered later runs at once for the parts that have rules', async () => {
    const { context, content, settings, answer, applied } = setup();
    content.setType('element');
    settings.setType('settings-element');
    await answer('element');
    const callback = vi.fn<ApplyEffectiveRules>();

    context.onApply(callback);

    expect(callback).toHaveBeenCalledTimes(1);
    expect(applied(callback)).toEqual([['content', 'element']]);
  });

  it('unregistering stops both parts', async () => {
    const { context, content, settings, workspace, answer } = setup();
    const callback = vi.fn<ApplyEffectiveRules>();
    const unregister = context.onApply(callback);
    content.setType('element');
    settings.setType('settings-element');
    callback.mockClear();

    unregister();
    await answer('element');
    await answer('settings-element');
    // Also for a block workspace that comes after it.
    mocks.provide.get(BLOCK)!(undefined);
    mocks.provide.get(BLOCK)!(workspace);

    expect(callback).not.toHaveBeenCalled();
  });

  it('the structure hold of both parts is in place before the first await', async () => {
    const { content, settings } = setup();

    // No await before this line.
    expect([content.viewRules(), settings.viewRules()]).toEqual([[HOLD], [HOLD]]);

    content.loadStructure();
    await settled();
    expect([content.viewRules(), settings.viewRules()]).toEqual([[], [HOLD]]);
  });

  it('takes everything off when the block workspace goes, and starts again when it comes back', async () => {
    const { context, workspace, content, settings, answer, forContentType } = setup();
    context.onApply((rules, target) => target.applier.set('test', rules ? [{ propertyKey: 'p', view: false }] : []));
    content.setType('element');
    await answer('element');
    expect(content.viewRules()).toEqual([HOLD, 'DocTypeRules.test.p']);

    mocks.provide.get(BLOCK)!(undefined);
    expect([content.viewRules(), settings.viewRules()]).toEqual([[], []]);
    mocks.provide.get(BLOCK)!(workspace);
    expect(content.viewRules()).toEqual([HOLD, LOADING]);
    await answer('element');

    expect(content.viewRules()).toEqual([HOLD, 'DocTypeRules.test.p']);
    expect(forContentType).toHaveBeenCalledTimes(2);
  });

  describe('on destroyed guards', () => {
    beforeEach(() => void vi.useFakeTimers());
    afterEach(() => void vi.useRealTimers());

    it('is done with the guards when Umbraco destroys the workspace, which takes its context away first', async () => {
      const { context, content, settings } = setup();
      content.setType('element');
      content.loadStructure();
      await vi.advanceTimersByTimeAsync(0);

      mocks.provide.get(BLOCK)!(undefined);
      content.destroy();
      settings.destroy();
      settings.loadStructure();

      expect(() => context.destroy()).not.toThrow();
      await vi.advanceTimersByTimeAsync(5000);
    });
  });

  it('is registered for the block workspace with the class itself', () => {
    expect(String(UMB_DOCTYPE_BLOCK_RULES_CONTEXT)).toBe('DocTypeRules.BlockRulesContext');
    const manifest = manifests.find(({ alias }) => alias === 'DocTypeRules.WorkspaceContext.BlockRules');
    expect(manifest).toMatchObject({
      type: 'workspaceContext',
      conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Block' }],
    });
    // Not a function that imports it: a lazy context arrives after Umbraco's property list has run.
    expect((manifest as { api?: unknown }).api).toBe(DocTypeRulesBlockRulesContext);
  });
});
