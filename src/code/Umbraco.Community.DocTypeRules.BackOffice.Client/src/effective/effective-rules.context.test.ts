import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbArrayState, UmbObjectState, UmbStringState } from '@umbraco-cms/backoffice/observable-api';
import { manifests } from '../manifests.js';
import type { EffectiveRules } from '../rules/types.js';
import { UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT } from './effective-rules.context-token.js';
import type { ApplyEffectiveRules } from './current-document-rules.js';
import { DocTypeRulesEffectiveRulesContext } from './effective-rules.context.js';
import { RULES_WAIT_LIMIT_MS } from './property-rule-applier.js';

// Checks the wiring to Umbraco against small stand-ins. The sequences follow UmbEntityDetailWorkspaceContextBase.

const mocks = vi.hoisted(() => ({
  contexts: new Map<unknown, unknown>(),
  /** What a consumer is called with when its context comes or goes. */
  provide: new Map<unknown, (context: unknown) => void>(),
  send: vi.fn(),
}));

vi.mock('@umbraco-cms/backoffice/class-api', () => ({
  UmbContextBase: class {
    #consumers: Array<(context: unknown) => void> = [];
    #observers = new Map<unknown, { unsubscribe(): void }>();
    consumeContext(token: unknown, callback: (context: unknown) => void) {
      this.#consumers.push(callback);
      mocks.provide.set(token, callback);
      callback(mocks.contexts.get(token));
    }
    observe(
      source: { subscribe(callback: (value: unknown) => void): { unsubscribe(): void } } | undefined,
      callback: (value: unknown) => void,
      alias: unknown,
    ) {
      // The order of Umbraco: the new observer runs, then the one with the same alias goes.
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
vi.mock('@umbraco-cms/backoffice/document', () => ({ UMB_DOCUMENT_WORKSPACE_CONTEXT: 'document-workspace' }));
vi.mock('@umbraco-cms/backoffice/validation', () => ({ UMB_VALIDATION_CONTEXT: 'validation' }));
vi.mock('@umbraco-cms/backoffice/variant', () => ({ UmbVariantId: class {} }));
// The manifests hold this class itself, and its Umbraco modules do not load here.
vi.mock('./block-rules.context.js', () => ({ DocTypeRulesBlockRulesContext: class {} }));
vi.mock('../groups/group-rules.context.js', () => ({ GroupRulesDocumentContext: class {}, GroupRulesBlockContext: class {} }));
vi.mock('../show-when/show-when.context.js', () => ({ DocTypeRulesShowWhenBlockContext: class {}, DocTypeRulesShowWhenDocumentContext: class {} }));
vi.mock('../mandatory-when/mandatory-when.context.js', () => ({ DocTypeRulesMandatoryWhenBlockContext: class {}, DocTypeRulesMandatoryWhenDocumentContext: class {} }));
vi.mock('../rules/rules.requests.js', () => ({ createLoadEffectiveRules: () => mocks.send }));

type Data = { unique: string; documentType: { unique: string }; values?: string[] };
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
  clearRules() {
    this.#rules.setValue([]);
  }
  destroy() {
    this.#rules = undefined as never;
  }
}

class FakeWorkspace {
  #unique = new UmbStringState<string | undefined>(undefined);
  #data = new UmbObjectState<Data | undefined>(undefined);
  #ownerContentType = new UmbObjectState<{ unique: string } | undefined>(undefined);
  unique = this.#unique.asObservable();
  data = this.#data.asObservable();
  values = this.#data.asObservablePart((data) => data?.values);
  structure = { ownerContentType: this.#ownerContentType.asObservable(), getContentTypes: () => [] };
  propertyViewGuard = new FakeGuard();
  propertyWriteGuard = new FakeGuard();

  getValues() {
    return this.#data.getValue()?.values;
  }
  /** Umbraco's `resetState`, in its order. The unique stays. */
  reset() {
    this.#data.setValue(undefined);
    this.#ownerContentType.setValue(undefined);
    this.propertyViewGuard.clearRules();
    this.propertyWriteGuard.clearRules();
  }
  /** Umbraco's `load`: resets, sets the unique, and the rest arrives later. */
  open(unique: string) {
    this.reset();
    this.#unique.setValue(unique);
  }
  /** The structure manager loads the document type, before the data is set. */
  loadStructure(type: string) {
    this.#ownerContentType.setValue({ unique: type });
  }
  arrive(unique: string, type: string, values: string[] = []) {
    this.#data.setValue({ unique, documentType: { unique: type }, values });
  }
}

const rulesOf = (key: string): EffectiveRules => ({ documentTypeKey: key, document: { of: key }, properties: {}, containers: {} });
const settled = () => new Promise((resolve) => setTimeout(resolve));

const setup = () => {
  const workspace = new FakeWorkspace();
  mocks.contexts.set('document-workspace', workspace);
  const context = new DocTypeRulesEffectiveRulesContext({} as never);
  const seen: Array<EffectiveRules | undefined> = [];
  const failed: boolean[] = [];
  context.rules.subscribe((rules) => seen.push(rules));
  context.loadFailed.subscribe((value) => failed.push(value as boolean));
  const callback = vi.fn();
  // One argument: the public contract.
  context.onApply((rules) => callback(rules));

  const viewRules = () => workspace.propertyViewGuard.getRules().map((rule) => rule.unique);

  return { workspace, context, callback, viewRules, rules: () => seen.at(-1), loadFailed: () => failed.at(-1) };
};

describe('effective rules context', () => {
  beforeEach(() => {
    mocks.contexts.clear();
    mocks.provide.clear();
    mocks.send.mockReset();
    mocks.send.mockImplementation(async (keys: string[]) => ({ data: { items: keys.map(rulesOf) } }));
  });

  it('loads the rules of the document type of the open document, once', async () => {
    const { workspace, callback, rules } = setup();

    workspace.open('doc1');
    workspace.arrive('doc1', 'a');
    await settled();
    callback.mockClear();
    workspace.arrive('doc1', 'a', ['typed']);
    await settled();

    expect(mocks.send.mock.calls).toEqual([[['a']]]);
    expect(rules()).toEqual(rulesOf('a'));
    expect(callback).not.toHaveBeenCalled();
  });

  it('does not give the previous document type to the next document while that one loads', async () => {
    const { workspace, callback, rules } = setup();
    workspace.open('doc1');
    workspace.arrive('doc1', 'a');
    await settled();
    callback.mockClear();

    workspace.open('doc2');
    // A late answer of Umbraco for the previous document.
    workspace.arrive('doc1', 'a');
    await settled();

    expect(rules()).toBeUndefined();
    expect(callback.mock.calls.every(([value]) => value === undefined)).toBe(true);

    workspace.arrive('doc2', 'b');
    await settled();

    expect(rules()).toEqual(rulesOf('b'));
    expect(callback).toHaveBeenLastCalledWith(rulesOf('b'));
  });

  it('runs the callbacks again for another document of the same type, without another request', async () => {
    const { workspace, callback } = setup();
    workspace.open('doc1');
    workspace.arrive('doc1', 'a');
    await settled();
    callback.mockClear();

    workspace.open('doc2');
    workspace.arrive('doc2', 'a');
    await settled();

    expect(callback).toHaveBeenLastCalledWith(rulesOf('a'));
    expect(mocks.send).toHaveBeenCalledTimes(1);
  });

  it('flags a failed load, warns once and retries with the next document', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    mocks.send.mockResolvedValueOnce({ error: { status: 500 } });
    const { workspace, rules, loadFailed } = setup();

    workspace.open('doc1');
    workspace.arrive('doc1', 'a');
    await settled();

    expect(rules()).toBeUndefined();
    expect(loadFailed()).toBe(true);
    expect(warn).toHaveBeenCalledTimes(1);

    workspace.open('doc2');
    workspace.arrive('doc2', 'a');
    await settled();

    expect(loadFailed()).toBe(false);
    expect(rules()).toEqual(rulesOf('a'));
    warn.mockRestore();
  });

  it('starts loading when the owner content type is known, before the data', async () => {
    const { workspace, rules, viewRules } = setup();

    workspace.open('doc1');
    expect(mocks.send).not.toHaveBeenCalled();
    workspace.loadStructure('a');

    expect(mocks.send.mock.calls).toEqual([[['a']]]);
    expect(viewRules()).toEqual(['DocTypeRules.Loading']);
    await settled();
    expect(rules()).toEqual(rulesOf('a'));
    expect(viewRules()).toEqual([]);
  });

  it('does not use data of the previous document', async () => {
    const { workspace, rules } = setup();
    workspace.open('doc2');

    workspace.arrive('doc1', 'a');
    workspace.loadStructure('a');
    await settled();

    expect(mocks.send).not.toHaveBeenCalled();
    expect(rules()).toBeUndefined();
  });

  it("the data's type replaces the owner type", async () => {
    const { workspace, rules } = setup();
    workspace.open('doc2');
    // A late load of the previous page.
    workspace.loadStructure('a');
    await settled();
    expect(rules()).toEqual(rulesOf('a'));

    workspace.arrive('doc2', 'b');
    expect(rules()).toBeUndefined();
    await settled();

    expect(rules()).toEqual(rulesOf('b'));
  });

  it('starts over when the workspace resets', async () => {
    const { workspace, callback, rules, viewRules } = setup();
    workspace.open('doc1');
    workspace.loadStructure('a');
    workspace.arrive('doc1', 'a');
    await settled();
    callback.mockClear();

    workspace.reset();
    expect(rules()).toBeUndefined();
    expect(callback).toHaveBeenLastCalledWith(undefined);
    expect(viewRules()).toEqual([]);

    workspace.loadStructure('a');
    expect(callback).toHaveBeenLastCalledWith(rulesOf('a'));
    workspace.open('doc2');
    workspace.loadStructure('b');
    expect(viewRules()).toEqual(['DocTypeRules.Loading']);
    await settled();

    expect(rules()).toEqual(rulesOf('b'));
    expect(viewRules()).toEqual([]);
  });

  it('requests a type once when both give the same', async () => {
    const { workspace, callback } = setup();
    workspace.open('doc1');
    callback.mockClear();

    workspace.loadStructure('a');
    workspace.arrive('doc1', 'a');
    await settled();

    expect(mocks.send.mock.calls).toEqual([[['a']]]);
    expect(callback.mock.calls).toEqual([[undefined], [rulesOf('a')]]);
  });

  it("gives the page's validation context to the target", async () => {
    const { workspace, context } = setup();
    const apply = vi.fn<ApplyEffectiveRules>();
    context.onApply(apply);
    workspace.open('doc1');
    workspace.arrive('doc1', 'a');
    await settled();
    const target = apply.mock.lastCall![1];
    expect(target.part).toBe('document');
    expect(target.validation).toBeUndefined();

    const validation = {};
    mocks.provide.get('validation')!(validation);

    expect(target.validation).toBe(validation);
  });

  it('puts the decisions of a feature back on the page that opens next', async () => {
    const { workspace, context, viewRules } = setup();
    context.onApply((rules, target) => target.applier.set('test', rules ? [{ propertyKey: 'p', view: false }] : []));

    workspace.open('doc1');
    workspace.loadStructure('a');
    await settled();
    expect(viewRules()).toEqual(['DocTypeRules.test.p']);
    workspace.open('doc2');
    expect(viewRules()).toEqual([]);
    workspace.loadStructure('a');

    expect(viewRules()).toEqual(['DocTypeRules.test.p']);
  });

  it('lets the callbacks clean up when the workspace goes, and starts again when it comes back', async () => {
    const { workspace, context, viewRules, rules } = setup();
    context.onApply((rules, target) => target.applier.set('test', rules ? [{ propertyKey: 'p', view: false }] : []));
    workspace.open('doc1');
    workspace.loadStructure('a');
    await settled();

    mocks.provide.get('document-workspace')!(undefined);
    expect(rules()).toBeUndefined();
    expect(viewRules()).toEqual([]);
    mocks.provide.get('document-workspace')!(workspace);

    expect(viewRules()).toEqual(['DocTypeRules.test.p']);
  });

  it('does not put the rules of one workspace on the next', async () => {
    const { workspace, context } = setup();
    workspace.open('doc1');
    workspace.loadStructure('a');
    await settled();
    const apply = vi.fn<ApplyEffectiveRules>();
    context.onApply(apply);
    apply.mockClear();
    const next = new FakeWorkspace();

    mocks.provide.get('document-workspace')!(next);

    const forNext = apply.mock.calls.filter(([, target]) => target.propertyViewGuard === (next.propertyViewGuard as unknown));
    expect(forNext.every(([rules]) => rules === undefined)).toBe(true);
    expect(apply.mock.calls[0]).toEqual([undefined, expect.objectContaining({ propertyViewGuard: workspace.propertyViewGuard })]);
  });

  it('gives element types their rules', async () => {
    const { context } = setup();

    expect(await context.forContentType('element')).toEqual(rulesOf('element'));
  });

  it('can be destroyed while a load is on the way', async () => {
    const { workspace, context, callback } = setup();
    workspace.open('doc1');
    workspace.arrive('doc1', 'a');
    callback.mockClear();

    context.destroy();
    await settled();

    expect(callback).not.toHaveBeenCalled();
  });

  describe('after the wait limit', () => {
    beforeEach(() => void vi.useFakeTimers());
    afterEach(() => void vi.useRealTimers());

    it('applies rules that arrive after the limit', async () => {
      let answer!: (value: unknown) => void;
      mocks.send.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
      const { workspace, context, viewRules } = setup();
      context.onApply((rules, target) => target.applier.set('test', rules ? [{ propertyKey: 'p', view: false }] : []));
      workspace.open('doc1');
      workspace.loadStructure('a');
      expect(viewRules()).toEqual(['DocTypeRules.Loading']);

      await vi.advanceTimersByTimeAsync(RULES_WAIT_LIMIT_MS);
      expect(viewRules()).toEqual([]);

      // The same document and type: no second wait.
      workspace.arrive('doc1', 'a');
      expect(viewRules()).toEqual([]);

      answer({ data: { items: [rulesOf('a')] } });
      await vi.advanceTimersByTimeAsync(0);
      expect(viewRules()).toEqual(['DocTypeRules.test.p']);
    });
  });

  describe('on destroyed guards', () => {
    beforeEach(() => void vi.useFakeTimers());
    afterEach(() => void vi.useRealTimers());

    it('leaves the guards alone after destroy, also when the answer, the limit or a feature comes later', async () => {
      const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
      let answer!: (value: unknown) => void;
      mocks.send.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
      const { workspace, context, callback } = setup();
      const apply = vi.fn<ApplyEffectiveRules>();
      context.onApply(apply);
      workspace.open('doc1');
      workspace.loadStructure('a');
      const [, target] = apply.mock.lastCall!;
      callback.mockClear();
      apply.mockClear();

      context.destroy();
      workspace.propertyViewGuard.destroy();
      workspace.propertyWriteGuard.destroy();
      answer({ data: { items: [rulesOf('a')] } });
      await vi.advanceTimersByTimeAsync(RULES_WAIT_LIMIT_MS);
      target.applier.set('test', [{ propertyKey: 'p', view: false }]);

      expect(callback).not.toHaveBeenCalled();
      expect(apply).not.toHaveBeenCalled();
      expect(warn).not.toHaveBeenCalled();
      warn.mockRestore();
    });

    it('is done with the guards when Umbraco destroys the workspace, which takes its context away first', async () => {
      const { workspace, context } = setup();
      workspace.open('doc1');
      workspace.loadStructure('a');

      mocks.provide.get('document-workspace')!(undefined);
      workspace.propertyViewGuard.destroy();
      workspace.propertyWriteGuard.destroy();

      expect(() => context.destroy()).not.toThrow();
      await vi.advanceTimersByTimeAsync(RULES_WAIT_LIMIT_MS);
    });
  });

  it('is registered for the document workspace under the alias features consume', () => {
    expect(String(UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT)).toBe('DocTypeRules.EffectiveRulesContext');
    const manifest = manifests.find(({ alias }) => alias === 'DocTypeRules.WorkspaceContext.Document');
    expect(manifest).toMatchObject({
      type: 'workspaceContext',
      conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Document' }],
    });
    // Not a function that imports it: the properties wait for the rules only when the context is there before them.
    expect((manifest as { api?: unknown }).api).toBe(DocTypeRulesEffectiveRulesContext);
  });
});
