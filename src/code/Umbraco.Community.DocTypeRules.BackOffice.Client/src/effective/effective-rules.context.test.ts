import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbObjectState, UmbStringState } from '@umbraco-cms/backoffice/observable-api';
import { manifests } from '../manifests.js';
import type { EffectiveRules } from '../rules/types.js';
import { UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT } from './effective-rules.context-token.js';
import { DocTypeRulesEffectiveRulesContext } from './effective-rules.context.js';

// Checks the wiring to Umbraco against small stand-ins. The sequences follow UmbEntityDetailWorkspaceContextBase.

const mocks = vi.hoisted(() => ({ contexts: new Map<unknown, unknown>(), send: vi.fn() }));

vi.mock('@umbraco-cms/backoffice/class-api', () => ({
  UmbContextBase: class {
    #consumers: Array<(context: unknown) => void> = [];
    consumeContext(token: unknown, callback: (context: unknown) => void) {
      this.#consumers.push(callback);
      callback(mocks.contexts.get(token));
    }
    observe(source: { subscribe(callback: (value: unknown) => void): unknown } | undefined, callback: (value: unknown) => void) {
      if (source) {
        source.subscribe(callback);
      } else {
        callback(undefined);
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
vi.mock('@umbraco-cms/backoffice/document', () => ({ UMB_DOCUMENT_WORKSPACE_CONTEXT: 'document-workspace' }));
vi.mock('../rules/rules.requests.js', () => ({ createLoadEffectiveRules: () => mocks.send }));

type Data = { unique: string; documentType: { unique: string }; values?: string[] };

class FakeWorkspace {
  #unique = new UmbStringState<string | undefined>(undefined);
  #data = new UmbObjectState<Data | undefined>(undefined);
  unique = this.#unique.asObservable();
  data = this.#data.asObservable();

  /** Umbraco's `load`: clears the data, sets the unique, and the data arrives later. */
  open(unique: string) {
    this.#data.setValue(undefined);
    this.#unique.setValue(unique);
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
  context.onApply(callback);

  return { workspace, context, callback, rules: () => seen.at(-1), loadFailed: () => failed.at(-1) };
};

describe('effective rules context', () => {
  beforeEach(() => {
    mocks.contexts.clear();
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

  it('is registered for the document workspace under the alias features consume', () => {
    expect(String(UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT)).toBe('DocTypeRules.EffectiveRulesContext');
    expect(manifests.find((manifest) => manifest.alias === 'DocTypeRules.WorkspaceContext.Document')).toMatchObject({
      type: 'workspaceContext',
      conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Document' }],
    });
  });
});
