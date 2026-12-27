import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { EffectiveRules } from '../rules/types.js';
import { PropertyRuleApplier, RULES_WAIT_LIMIT_MS, type PropertyRuleApplierTarget } from './property-rule-applier.js';

vi.mock('@umbraco-cms/backoffice/variant', () => ({
  UmbVariantId: class {
    culture: string | null;
    segment: string | null;
    constructor(culture?: string | null, segment?: string | null) {
      this.culture = culture ?? null;
      this.segment = segment ?? null;
    }
  },
}));

type Rule = { unique: string | symbol; permitted: boolean; propertyType?: { unique: string }; variantId?: { culture: string | null } };

/** Keeps rules like Umbraco's UmbGuardManagerBase, including its default of `permitted: true`. */
class FakeGuard {
  #rules: Rule[] = [];
  /** How often the list was written. */
  writes = 0;

  addRule(rule: Partial<Rule>) {
    const added: Rule = { ...rule, unique: rule.unique ?? Symbol(), permitted: rule.permitted ?? true };
    this.#rules = [...this.#rules.filter((x) => x.unique !== added.unique), added];
    this.writes++;
    return added.unique;
  }
  addRules(rules: Array<Partial<Rule>>) {
    rules.forEach((rule) => this.addRule(rule));
  }
  removeRule(unique: string | symbol) {
    this.removeRules([unique]);
  }
  removeRules(uniques: Array<string | symbol>) {
    this.#rules = this.#rules.filter((x) => !uniques.includes(x.unique));
    this.writes++;
  }
  getRules() {
    return this.#rules;
  }
  clearRules() {
    this.#rules = [];
  }
  uniques() {
    return this.#rules.map((rule) => rule.unique);
  }
}

type Message = { type: string; key: string; path: string; body: string };

/** Keeps messages like Umbraco's UmbValidationMessagesManager. */
class FakeMessages {
  #messages: Message[] = [];

  add(type: string, path: string) {
    this.#messages = [...this.#messages, { type, path, key: String(this.#messages.length), body: 'Required' }];
  }
  getNotFilteredMessages() {
    return this.#messages;
  }
  removeMessagesByTypeAndPath(type: string, path: string) {
    this.#messages = this.#messages.filter((x) => !(x.type === type && x.path === path));
  }
  left() {
    return this.#messages.map((x) => `${x.type} ${x.path}`);
  }
}

const rulesWith = (properties: EffectiveRules['properties']): EffectiveRules => ({
  documentTypeKey: 'type',
  document: {},
  properties,
  containers: {},
});

/** The path Umbraco gives the messages of a property (UmbDataPathPropertyValueQuery). */
const path = (alias: string, culture: string | null = null, segment: string | null = null) => {
  const text = (value: string | null) => (value ? `'${value}'` : 'null');
  return `$.values[?(@.alias == '${alias}' && @.culture == ${text(culture)} && @.segment == ${text(segment)})].value`;
};

const setup = () => {
  const view = new FakeGuard();
  const write = new FakeGuard();
  const messages = new FakeMessages();
  const contentTypes = [
    { properties: [{ unique: 'p1', alias: 'title' }] },
    { properties: [{ unique: 'p2', alias: 'titleLong' }] },
  ];
  const target = {
    propertyViewGuard: view,
    propertyWriteGuard: write,
    structure: { getContentTypes: () => contentTypes },
    validation: { messages } as { messages: FakeMessages } | undefined,
  };
  const applier = new PropertyRuleApplier(target as unknown as PropertyRuleApplierTarget);

  return { view, write, messages, target, applier };
};

describe('property rule applier: decisions', () => {
  it('adds a deny rule per decision', () => {
    const { applier, view } = setup();

    applier.set('Hide', [
      { propertyKey: 'p1', view: false },
      { propertyKey: 'p2', culture: 'en-US', view: false },
    ]);

    expect(view.getRules()).toEqual([
      { unique: 'DocTypeRules.Hide.p1', permitted: false, propertyType: { unique: 'p1' } },
      {
        unique: 'DocTypeRules.Hide.p2.en-US',
        permitted: false,
        propertyType: { unique: 'p2' },
        variantId: { culture: 'en-US', segment: null },
      },
    ]);
    expect(view.getRules()[0]).not.toHaveProperty('variantId');
  });

  it('uses the view guard for view and the write guard for write', () => {
    const { applier, view, write } = setup();

    applier.set('Feature', [
      { propertyKey: 'p1', view: false },
      { propertyKey: 'p2', write: false },
      { propertyKey: 'p3', view: false, write: false },
      { propertyKey: 'p4' },
    ]);

    expect(view.uniques()).toEqual(['DocTypeRules.Feature.p1', 'DocTypeRules.Feature.p3']);
    expect(write.uniques()).toEqual(['DocTypeRules.Feature.p2', 'DocTypeRules.Feature.p3']);
  });

  it('removes the rules that are no longer in the list', () => {
    const { applier, view, write } = setup();
    applier.set('Hide', [
      { propertyKey: 'p1', view: false, write: false },
      { propertyKey: 'p2', view: false },
      { propertyKey: 'p3', culture: 'en-US', view: false },
    ]);

    applier.set('Hide', [
      { propertyKey: 'p1', view: false },
      { propertyKey: 'p3', culture: 'da-DK', view: false },
    ]);

    expect(view.uniques()).toEqual(['DocTypeRules.Hide.p1', 'DocTypeRules.Hide.p3.da-DK']);
    expect(write.uniques()).toEqual([]);

    applier.set('Hide', []);

    expect(view.uniques()).toEqual([]);
  });

  it('leaves rules of other features and of Umbraco alone', () => {
    const { applier, view, write } = setup();
    const umbraco = Symbol('umbraco');
    const others = [umbraco, 'UMB_PROPERTY', 'DocTypeRules.BlockStructure', 'DocTypeRules.Hide', 'DocTypeRules.HideMore.p1'];

    for (const guard of [view, write]) {
      others.forEach((unique) => guard.addRule({ unique, permitted: false }));
    }

    applier.set('Other', [{ propertyKey: 'p1', view: false, write: false }]);
    applier.set('Hide', [{ propertyKey: 'p1', view: false, write: false }]);
    applier.set('Hide', []);
    applier.hold();
    applier.release();
    applier.destroy();

    expect(view.uniques()).toEqual([...others, 'DocTypeRules.Other.p1']);
    expect(write.uniques()).toEqual([...others, 'DocTypeRules.Other.p1']);
  });

  it('never adds permitted true', () => {
    const { applier, view, write } = setup();

    applier.hold();
    applier.set('Feature', [
      { propertyKey: 'p1', view: false, write: false },
      // What a caller without type checking could pass.
      { propertyKey: 'p2', view: true, write: true } as never,
    ]);

    expect(view.uniques()).toEqual(['DocTypeRules.Loading', 'DocTypeRules.Feature.p1']);
    expect([...view.getRules(), ...write.getRules()].every((rule) => rule.permitted === false)).toBe(true);
  });

  it('adds again what Umbraco cleared', () => {
    const { applier, view, write } = setup();
    const decisions = [{ propertyKey: 'p1', view: false, write: false } as const];
    applier.set('Hide', decisions);

    view.clearRules();
    write.clearRules();
    applier.set('Hide', decisions);

    expect(view.uniques()).toEqual(['DocTypeRules.Hide.p1']);
    expect(write.uniques()).toEqual(['DocTypeRules.Hide.p1']);
  });

  it('does not touch rules that are already there', () => {
    const { applier, view, write } = setup();
    applier.set('Hide', [{ propertyKey: 'p1', view: false, write: false }]);
    const [before] = view.getRules();
    view.writes = 0;
    write.writes = 0;

    applier.set('Hide', [{ propertyKey: 'p1', view: false, write: false }]);

    expect([view.writes, write.writes]).toEqual([0, 0]);

    applier.set('Hide', [
      { propertyKey: 'p1', view: false, write: false },
      { propertyKey: 'p2', view: false },
    ]);

    expect(view.getRules()[0]).toBe(before);
    expect([view.writes, write.writes]).toEqual([1, 0]);
  });

  it('skips a view decision for a property that cannot be hidden, and keeps its write decision', () => {
    const { applier, view, write } = setup();
    const decisions = [
      { propertyKey: 'p1', view: false, write: false } as const,
      { propertyKey: 'p2', view: false } as const,
    ];
    applier.useRules(rulesWith({ p1: { canHide: false }, p2: { canHide: true } }));

    applier.set('Hide', decisions);

    expect(view.uniques()).toEqual(['DocTypeRules.Hide.p2']);
    expect(write.uniques()).toEqual(['DocTypeRules.Hide.p1']);

    applier.useRules(rulesWith({ p2: { canHide: false } }));
    applier.set('Hide', decisions);

    expect(view.uniques()).toEqual(['DocTypeRules.Hide.p1']);

    applier.useRules(undefined);
    applier.set('Hide', decisions);

    expect(view.uniques()).toEqual(['DocTypeRules.Hide.p1', 'DocTypeRules.Hide.p2']);
  });

  it.each(['with.dot', 'Loading', ''])('rejects the feature name "%s"', (feature) => {
    const { applier, view } = setup();

    expect(() => applier.set(feature, [{ propertyKey: 'p1', view: false }])).toThrow(/feature name/);
    expect(view.uniques()).toEqual([]);
  });
});

describe('property rule applier: messages', () => {
  it('removes client messages of a property that becomes hidden', () => {
    const { applier, messages } = setup();
    messages.add('client', path('title'));
    messages.add('client', path('title', 'en-US', 'vip'));
    messages.add('client', `${path('title')}.contentData[?(@.key == 'b1')].values[?(@.alias == 'x')].value`);

    applier.set('Hide', [{ propertyKey: 'p1', view: false }]);

    expect(messages.left()).toEqual([]);
  });

  it("removes only the messages of the decision's culture", () => {
    const { applier, messages } = setup();
    messages.add('client', path('title', 'en-US'));
    messages.add('client', path('title', 'da-DK'));
    messages.add('client', path('title'));

    applier.set('Hide', [{ propertyKey: 'p1', culture: 'en-US', view: false }]);

    expect(messages.left()).toEqual([`client ${path('title', 'da-DK')}`, `client ${path('title')}`]);
  });

  it('leaves server messages, other properties and an alias that starts the same', () => {
    const { applier, messages } = setup();
    messages.add('server', path('title'));
    messages.add('client', path('intro'));
    messages.add('client', path('titleLong'));
    messages.add('client', '$.variants[0].name');
    // A property with the same alias inside a block of another property.
    messages.add('client', `${path('blocks')}.contentData[?(@.key == 'b1')].values[?(@.alias == 'title')].value`);
    const before = messages.left();

    applier.set('Hide', [{ propertyKey: 'p1', view: false }]);

    expect(messages.left()).toEqual(before);
  });

  it('leaves the messages of a property that is not hidden', () => {
    const { applier, messages } = setup();
    applier.useRules(rulesWith({ p1: { canHide: false } }));
    messages.add('client', path('title'));
    messages.add('client', path('titleLong'));

    applier.set('Hide', [
      { propertyKey: 'p1', view: false },
      { propertyKey: 'p2', write: false },
    ]);

    expect(messages.left()).toHaveLength(2);
  });

  it('removes nothing for a property that was hidden already', () => {
    const { applier, messages } = setup();
    applier.set('Hide', [{ propertyKey: 'p1', view: false }]);
    messages.add('client', path('title'));

    applier.set('Hide', [{ propertyKey: 'p1', view: false }]);

    expect(messages.left()).toHaveLength(1);
  });

  it('works without a validation context', () => {
    const { applier, target, view } = setup();
    target.validation = undefined;

    applier.set('Hide', [{ propertyKey: 'p1', view: false }]);

    expect(view.uniques()).toEqual(['DocTypeRules.Hide.p1']);
  });
});

describe('property rule applier: loading', () => {
  const loading = 'DocTypeRules.Loading';

  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('hold denies every property', () => {
    const { applier, view, write } = setup();

    applier.hold();

    expect(view.getRules()).toEqual([{ unique: loading, permitted: false }]);
    expect(view.getRules()[0]).not.toHaveProperty('propertyType');
    expect(write.getRules()).toEqual([]);
  });

  it('release removes it', () => {
    const { applier, view } = setup();
    applier.hold();

    applier.release();

    expect(view.getRules()).toEqual([]);
    expect(vi.getTimerCount()).toBe(0);
  });

  it('it goes after 3 seconds', () => {
    const { applier, view } = setup();
    applier.hold();

    vi.advanceTimersByTime(2999);
    expect(view.uniques()).toEqual([loading]);

    vi.advanceTimersByTime(1);
    expect(view.uniques()).toEqual([]);
    expect(RULES_WAIT_LIMIT_MS).toBe(3000);
  });

  it('hold after the limit does nothing until release', () => {
    const { applier, view } = setup();
    applier.hold();
    vi.advanceTimersByTime(RULES_WAIT_LIMIT_MS);

    applier.hold();

    expect(view.uniques()).toEqual([]);
    expect(vi.getTimerCount()).toBe(0);

    applier.release();
    applier.hold();

    expect(view.uniques()).toEqual([loading]);
    vi.advanceTimersByTime(RULES_WAIT_LIMIT_MS);
    expect(view.uniques()).toEqual([]);
  });

  it('hold twice does not extend the wait', () => {
    const { applier, view } = setup();
    applier.hold();
    vi.advanceTimersByTime(2000);

    applier.hold();
    expect(view.uniques()).toEqual([loading]);

    vi.advanceTimersByTime(1000);
    expect(view.uniques()).toEqual([]);
  });

  it('hold puts back what Umbraco cleared, within the same wait', () => {
    const { applier, view } = setup();
    applier.hold();
    vi.advanceTimersByTime(2000);
    view.clearRules();

    applier.hold();
    expect(view.uniques()).toEqual([loading]);

    vi.advanceTimersByTime(1000);
    expect(view.uniques()).toEqual([]);
  });

  it('a release gives the next hold its own full wait', () => {
    const { applier, view } = setup();
    applier.hold();
    vi.advanceTimersByTime(2000);
    applier.release();
    applier.hold();

    vi.advanceTimersByTime(2999);
    expect(view.uniques()).toEqual([loading]);

    vi.advanceTimersByTime(1);
    expect(view.uniques()).toEqual([]);
  });

  it('set works while holding and after the limit', () => {
    const { applier, view } = setup();
    applier.hold();

    applier.set('Hide', [{ propertyKey: 'p1', view: false }]);
    expect(view.uniques()).toEqual([loading, 'DocTypeRules.Hide.p1']);

    vi.advanceTimersByTime(RULES_WAIT_LIMIT_MS);
    expect(view.uniques()).toEqual(['DocTypeRules.Hide.p1']);

    applier.set('Hide', [{ propertyKey: 'p2', view: false }]);
    expect(view.uniques()).toEqual(['DocTypeRules.Hide.p2']);
  });

  it('destroy removes the loading rule and stops the timer', () => {
    const { applier, view } = setup();
    applier.hold();

    applier.destroy();

    expect(view.uniques()).toEqual([]);
    expect(vi.getTimerCount()).toBe(0);
  });

  it('does nothing after destroy', () => {
    const { applier, view } = setup();
    applier.destroy();

    applier.release();
    applier.hold();
    applier.set('Hide', [{ propertyKey: 'p1', view: false }]);

    expect(view.uniques()).toEqual([]);
    expect(vi.getTimerCount()).toBe(0);
  });
});
