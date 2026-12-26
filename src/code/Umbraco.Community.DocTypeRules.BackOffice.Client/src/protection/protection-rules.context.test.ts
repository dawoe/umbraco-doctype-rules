import { beforeEach, describe, expect, it, vi } from 'vitest';
import { RulesSavedEvent } from '../rules/rules-saved.event.js';
import type { EffectiveRules } from '../rules/types.js';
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
vi.mock('../rules/rules.requests.js', () => ({ createLoadEffectiveRules: () => mocks.send }));

const rulesOf = (key: string): EffectiveRules => ({ documentTypeKey: key, document: { of: key }, properties: {}, containers: {} });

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
    mocks.send.mockImplementation(async (keys: string[]) => ({ data: { items: keys.map(rulesOf) } }));
  });

  it('asks_once_per_type', async () => {
    const { context } = setup();

    const answers = await Promise.all([context.forContentType('a'), context.forContentType('a')]);

    expect(answers).toEqual([rulesOf('a'), rulesOf('a')]);
    expect(await context.forContentType('a')).toEqual(rulesOf('a'));
    expect(mocks.send.mock.calls).toEqual([[['a']]]);
  });

  it('asks_again_after_the_rules_of_that_type_were_saved', async () => {
    const { context, saved } = setup();
    await context.forContentType('a');

    saved('a');
    await context.forContentType('a');

    expect(mocks.send.mock.calls).toEqual([[['a']], [['a']]]);
  });

  it('keeps_other_types_after_a_save', async () => {
    const { context, saved } = setup();
    await context.forContentType('a');
    await context.forContentType('b');

    saved('a');
    await context.forContentType('b');

    expect(mocks.send.mock.calls).toEqual([[['a']], [['b']]]);
  });

  it('stops listening for saved rules when destroyed', async () => {
    const { context, saved } = setup();
    await context.forContentType('a');

    context.destroy();
    saved('a');
    await context.forContentType('a');

    expect(mocks.send).toHaveBeenCalledTimes(1);
  });

  it('gives undefined when loading failed', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    mocks.send.mockResolvedValueOnce({ error: { status: 500 } });
    const { context } = setup();

    expect(await context.forContentType('a')).toBeUndefined();
    expect(warn).toHaveBeenCalledTimes(1);
    warn.mockRestore();
  });

  it('is provided under the alias the condition consumes', () => {
    expect(String(UMB_DOCTYPE_PROTECTION_RULES_CONTEXT)).toBe('DocTypeRules.ProtectionRulesContext');
  });
});
