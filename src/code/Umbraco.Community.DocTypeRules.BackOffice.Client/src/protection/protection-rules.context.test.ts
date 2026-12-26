import { beforeEach, describe, expect, it, vi } from 'vitest';
import { RulesSavedEvent } from '../rules/rules-saved.event.js';
import { UMB_DOCTYPE_PROTECTION_RULES_CONTEXT } from './protection-rules.context-token.js';
import { DocTypeRulesProtectionRulesContext } from './protection-rules.context.js';

const mocks = vi.hoisted(() => ({ contexts: new Map<unknown, unknown>(), send: vi.fn() }));

vi.mock('@umbraco-cms/backoffice/class-api', () => ({
  UmbContextBase: class {
    #consumers: Array<(context: unknown) => void> = [];
    consumeContext(token: unknown, callback: (context: unknown) => void) {
      this.#consumers.push(callback);
      callback(mocks.contexts.get(token));
    }
    // As Umbraco does: the consume callbacks run once more, without a context.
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
vi.mock('@umbraco-cms/backoffice/action', () => ({ UMB_ACTION_EVENT_CONTEXT: 'action' }));
vi.mock('../rules/rules.requests.js', () => ({ createLoadProtectedTypes: () => mocks.send }));

const setup = () => {
  const events = new EventTarget();
  mocks.contexts.set('action', events);
  const context = new DocTypeRulesProtectionRulesContext({} as never);
  const saved = (unique: string) => events.dispatchEvent(new RulesSavedEvent(unique, {}));

  return { context, saved };
};

describe('protection rules context', () => {
  beforeEach(() => {
    mocks.contexts.clear();
    mocks.send.mockReset();
    mocks.send.mockResolvedValue({ data: { preventUnpublish: ['a'], preventDelete: ['a', 'b'] } });
  });

  it('asks once for all types', async () => {
    const { context } = setup();

    const answers = await Promise.all([context.getProtectedTypes(), context.getProtectedTypes()]);
    answers.push(await context.getProtectedTypes());

    for (const answer of answers) {
      expect(answer).toEqual({ preventUnpublish: new Set(['a']), preventDelete: new Set(['a', 'b']) });
    }
    expect(mocks.send).toHaveBeenCalledTimes(1);
  });

  it('asks again after rules were saved', async () => {
    const { context, saved } = setup();
    await context.getProtectedTypes();
    mocks.send.mockResolvedValue({ data: { preventUnpublish: [], preventDelete: [] } });

    saved('a');

    expect(await context.getProtectedTypes()).toEqual({ preventUnpublish: new Set(), preventDelete: new Set() });
    expect(mocks.send).toHaveBeenCalledTimes(2);
  });

  it('does not keep an answer from before a save that arrives after it', async () => {
    const { context, saved } = setup();
    let late!: (answer: unknown) => void;
    mocks.send.mockReturnValueOnce(new Promise((resolve) => (late = resolve)));
    const before = context.getProtectedTypes();

    saved('a');
    const after = context.getProtectedTypes();
    late({ error: { status: 500 } });
    vi.spyOn(console, 'warn').mockImplementationOnce(() => {});
    await before;
    await after;
    await context.getProtectedTypes();

    expect(mocks.send).toHaveBeenCalledTimes(2);
  });

  it('stops listening for saved rules when destroyed', async () => {
    const { context, saved } = setup();
    await context.getProtectedTypes();

    context.destroy();
    saved('a');
    await context.getProtectedTypes();

    expect(mocks.send).toHaveBeenCalledTimes(1);
  });

  it('gives undefined when loading failed, and asks again the next time', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    mocks.send.mockResolvedValueOnce({ error: { status: 500 } });
    const { context } = setup();

    expect(await context.getProtectedTypes()).toBeUndefined();
    expect(warn).toHaveBeenCalledTimes(1);
    expect(await context.getProtectedTypes()).toBeDefined();
    warn.mockRestore();
  });

  it('is provided under the alias the condition consumes', () => {
    expect(String(UMB_DOCTYPE_PROTECTION_RULES_CONTEXT)).toBe('DocTypeRules.ProtectionRulesContext');
  });
});
