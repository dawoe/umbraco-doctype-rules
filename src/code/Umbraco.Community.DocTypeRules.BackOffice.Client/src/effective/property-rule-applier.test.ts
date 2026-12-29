import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbArrayState } from '@umbraco-cms/backoffice/observable-api';
import type { EffectiveRules } from '../rules/types.js';
import { PropertyRuleApplier, RULES_WAIT_LIMIT_MS, type PropertyRuleApplierTarget } from './property-rule-applier.js';
import { handleRemovedContainerRejections, markContainerRemoved } from './removed-container-rejections.js';

vi.mock('./removed-container-rejections.js', () => ({
  handleRemovedContainerRejections: vi.fn(),
  markContainerRemoved: vi.fn(),
}));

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

  // A dialog of a block never asks the server again, and Umbraco submits no dialog with a message in it.
  it('removes server messages of a property that becomes hidden, also below its value', () => {
    const { applier, messages } = setup();
    messages.add('server', path('title'));
    messages.add('server', `${path('title')}.contentData[?(@.key == 'b1')].values[?(@.alias == 'x')].value`);
    messages.add('server', path('intro'));

    applier.set('Hide', [{ propertyKey: 'p1', view: false }]);

    expect(messages.left()).toEqual([`server ${path('intro')}`]);
  });

  it('leaves messages of another type on a property that becomes hidden', () => {
    const { applier, messages } = setup();
    messages.add('DocTypeRules.MandatoryWhen', path('title'));

    applier.set('Hide', [{ propertyKey: 'p1', view: false }]);

    expect(messages.left()).toEqual([`DocTypeRules.MandatoryWhen ${path('title')}`]);
  });

  it('leaves other properties and an alias that starts the same', () => {
    const { applier, messages } = setup();
    messages.add('server', path('titleLong'));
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

type Container = { id: string; parent: { id: string } | null; name: string; type: string };
type ContentType = {
  unique: string;
  containers: Container[];
  properties: Array<{ unique: string; alias: string; container?: { id: string } | null }>;
};

/** Umbraco's structure manager as far as the removal uses it: the state is the real one. */
class FakeStructure {
  #types = new UmbArrayState<ContentType>([], (type) => type.unique);
  #load!: () => void;
  #fail!: (reason: Error) => void;
  #loaded = new Promise<void>((resolve, reject) => {
    this.#load = resolve;
    this.#fail = reject;
  });
  contentTypes = this.#types.asObservable();
  getContentTypes = () => this.#types.getValue();
  whenLoaded = () => this.#loaded;
  removeContainer: unknown = vi.fn(async (type: string, id: string, _args?: { preventRemovingProperties?: boolean }) => {
    await this.#loaded;
    const containers = this.getContentTypes()
      .find(({ unique }) => unique === type)!
      .containers.filter((container) => container.id !== id && container.parent?.id !== id);
    this.#types.updateOne(type, { containers });
  });

  set(...types: ContentType[]) {
    this.#types.setValue(types);
  }
  load() {
    this.#load();
    return settle();
  }
  fail() {
    this.#fail(new Error('not loaded'));
    return settle();
  }
  containers() {
    return this.getContentTypes().flatMap(({ containers }) => containers.map(({ id }) => id));
  }
}

/** Lets everything that waits for a settled promise run. */
const settle = () => new Promise<void>((resolve) => setTimeout(resolve));

const tab = (id: string, name = id): Container => ({ id, parent: null, name, type: 'Tab' });
const group = (id: string, parent: string): Container => ({ id, parent: { id: parent }, name: id, type: 'Group' });
const property = (unique: string, container?: string) => ({
  unique,
  alias: unique,
  container: container ? { id: container } : null,
});

const page: ContentType = {
  unique: 'page',
  containers: [tab('content', 'Content'), tab('seo', 'SEO'), group('meta', 'seo')],
  properties: [property('title', 'content'), property('robots', 'seo'), property('description', 'meta'), property('loose')],
};
const composition: ContentType = {
  unique: 'composition',
  containers: [tab('seo2', 'SEO')],
  properties: [property('canonical', 'seo2')],
};
const rule = (propertyKey: string, feature = 'Groups') => `DocTypeRules.${feature}/containers.${propertyKey}`;

const setupContainers = (...types: ContentType[]) => {
  const { view, write, messages, target } = setup();
  const structure = new FakeStructure();
  structure.set(...types);
  Object.assign(target, { structure });
  const applier = new PropertyRuleApplier(target as unknown as PropertyRuleApplierTarget);

  return { view, write, messages, target, structure, applier };
};

describe('property rule applier: containers', () => {
  let error: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    vi.clearAllMocks();
    error = vi.spyOn(console, 'error').mockImplementation(() => {});
  });
  afterEach(() => {
    error.mockRestore();
  });

  it('hides the properties at once and removes the container when the structure has loaded', async () => {
    const { applier, view, write, structure } = setupContainers(page);

    applier.removeContainers('Groups', ['content']);

    expect(view.getRules()).toEqual([
      { unique: rule('title'), permitted: false, propertyType: { unique: 'title' } },
    ]);
    expect(write.getRules()).toEqual([]);
    await settle();
    expect(structure.removeContainer).not.toHaveBeenCalled();

    await structure.load();

    expect(structure.removeContainer).toHaveBeenCalledTimes(1);
    expect(structure.removeContainer).toHaveBeenCalledWith('page', 'content', { preventRemovingProperties: true });
    expect(structure.containers()).toEqual(['seo', 'meta']);
    expect(view.uniques()).toEqual([rule('title')]);
    expect(error).not.toHaveBeenCalled();
  });

  it('removes the container of a composition from that composition', async () => {
    const { applier, structure } = setupContainers(page, composition);

    applier.removeContainers('Groups', ['seo2']);
    await structure.load();

    expect(structure.removeContainer).toHaveBeenCalledTimes(1);
    expect(structure.removeContainer).toHaveBeenCalledWith('composition', 'seo2', { preventRemovingProperties: true });
  });

  it('hides the properties of the groups in a tab, also after the removal', async () => {
    const { applier, view, structure } = setupContainers(page);

    applier.removeContainers('Groups', ['seo']);
    expect(view.uniques()).toEqual([rule('robots'), rule('description')]);

    await structure.load();

    expect(structure.containers()).toEqual(['content']);
    expect(view.uniques()).toEqual([rule('robots'), rule('description')]);
  });

  it('removes the client messages of the properties it hides', () => {
    const { applier, messages } = setupContainers(page);
    messages.add('client', path('title'));
    messages.add('client', path('robots'));

    applier.removeContainers('Groups', ['content']);

    expect(messages.left()).toEqual([`client ${path('robots')}`]);
  });

  it('does nothing for a container that is not there', async () => {
    const { applier, view, structure } = setupContainers(page);

    applier.removeContainers('Groups', ['unknown']);
    await structure.load();

    expect(structure.removeContainer).not.toHaveBeenCalled();
    expect(view.uniques()).toEqual([]);
    expect(error).not.toHaveBeenCalled();
  });

  it('still knows the properties of a container it removed earlier', async () => {
    const { applier, view, structure } = setupContainers(page);
    applier.removeContainers('Groups', ['seo']);
    await structure.load();

    // The same document type opened again: Umbraco keeps the structure, but not the guard rules.
    applier.removeContainers('Groups', []);
    view.clearRules();
    applier.removeContainers('Groups', ['seo']);
    await settle();

    expect(view.uniques()).toEqual([rule('robots'), rule('description')]);
    expect(structure.removeContainer).toHaveBeenCalledTimes(1);
  });

  it('removes a container that comes later, and one that comes back', async () => {
    const { applier, view, structure } = setupContainers(page);
    applier.removeContainers('Groups', ['seo2']);
    await structure.load();

    structure.set(page, composition);
    expect(view.uniques()).toEqual([rule('canonical')]);
    await settle();
    expect(structure.removeContainer).toHaveBeenCalledTimes(1);
    expect(structure.containers()).not.toContain('seo2');

    structure.set(page, composition);
    await settle();

    expect(structure.removeContainer).toHaveBeenCalledTimes(2);
    expect(structure.containers()).not.toContain('seo2');
    expect(view.uniques()).toEqual([rule('canonical')]);
  });

  it('calls once for several emissions before the structure has loaded', async () => {
    const { applier, structure } = setupContainers(page);
    applier.removeContainers('Groups', ['content']);

    structure.set(page, composition);
    structure.set(page);
    await structure.load();

    expect(structure.removeContainer).toHaveBeenCalledTimes(1);
  });

  it('leaves a tab with the same name of another content type alone', async () => {
    const { applier, view, structure } = setupContainers(page, composition);

    applier.removeContainers('Groups', ['seo2']);
    await structure.load();

    expect(structure.containers()).toEqual(['content', 'seo', 'meta']);
    expect(view.uniques()).toEqual([rule('canonical')]);
  });

  it('keeps a container that holds a property that cannot be hidden', async () => {
    const { applier, view, structure } = setupContainers(page);
    applier.useRules(rulesWith({ description: { canHide: false } }));

    applier.removeContainers('Groups', ['content', 'seo']);
    await structure.load();

    expect(structure.removeContainer).toHaveBeenCalledTimes(1);
    expect(structure.containers()).toEqual(['seo', 'meta']);
    expect(view.uniques()).toEqual([rule('title')]);
  });

  it('only hides the properties when Umbraco cannot remove containers, and says so once', async () => {
    // A module of its own: it reports once per page.
    vi.resetModules();
    const { PropertyRuleApplier: FreshApplier } = await import('./property-rule-applier.js');
    const { target, view, structure } = setupContainers(page);
    structure.removeContainer = undefined;
    const applier = new FreshApplier(target as unknown as PropertyRuleApplierTarget);
    const onUnsupported = vi.fn();

    applier.removeContainers('Groups', ['content', 'seo'], { onUnsupported });
    await structure.load();
    structure.set(page, composition);
    await settle();

    expect(view.uniques()).toEqual([rule('title'), rule('robots'), rule('description')]);
    expect(onUnsupported).toHaveBeenCalledTimes(1);

    applier.removeContainers('Groups', ['content'], { onUnsupported });
    await settle();
    expect(onUnsupported).toHaveBeenCalledTimes(2);

    applier.removeContainers('Groups', ['unknown'], { onUnsupported });
    applier.removeContainers('Groups', [], { onUnsupported });
    await settle();
    expect(onUnsupported).toHaveBeenCalledTimes(2);
    expect(error).toHaveBeenCalledTimes(1);
  });

  it.each([
    ['throws', () => { throw new Error('no'); }],
    ['rejects', () => Promise.reject(new Error('no'))],
  ])('keeps the properties hidden when the removal %s, and tries again', async (_, fail) => {
    const { applier, view, structure } = setupContainers(page);
    vi.mocked(structure.removeContainer as () => unknown).mockImplementationOnce(fail);
    const onUnsupported = vi.fn();

    applier.removeContainers('Groups', ['content'], { onUnsupported });
    await structure.load();

    expect(view.uniques()).toEqual([rule('title')]);
    expect(structure.containers()).toContain('content');
    expect(error).toHaveBeenCalledTimes(1);
    expect(onUnsupported).not.toHaveBeenCalled();
    expect(markContainerRemoved).not.toHaveBeenCalled();

    structure.set(page, composition);
    await settle();

    expect(structure.containers()).not.toContain('content');
    expect(error).toHaveBeenCalledTimes(1);
  });

  it('only hides the properties of a structure that fails to load, and warns once', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    const { applier, view, structure } = setupContainers(page);

    applier.removeContainers('Groups', ['content', 'seo']);
    await structure.fail();
    structure.set(page, composition);
    await settle();

    expect(view.uniques()).toEqual([rule('title'), rule('robots'), rule('description')]);
    expect(structure.removeContainer).not.toHaveBeenCalled();
    expect(warn).toHaveBeenCalledTimes(1);
    expect(warn).toHaveBeenCalledWith(expect.stringContaining('Doctype Rules'), new Error('not loaded'));
    warn.mockRestore();
  });

  it('does not warn about a structure that fails after destroy', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    const { applier, structure } = setupContainers(page);
    applier.removeContainers('Groups', ['content']);

    applier.destroy();
    await structure.fail();

    expect(warn).not.toHaveBeenCalled();
    warn.mockRestore();
  });

  it('keeps the decisions of the same feature and of other features apart', async () => {
    const { applier, view, structure } = setupContainers(page);
    applier.set('Groups', [{ propertyKey: 'title', view: false }]);
    applier.removeContainers('Groups', ['content']);
    applier.removeContainers('Other', ['seo']);
    await structure.load();

    applier.set('Groups', []);
    expect(view.uniques()).toEqual([rule('title'), rule('robots', 'Other'), rule('description', 'Other')]);

    applier.set('Groups', [{ propertyKey: 'loose', view: false }]);
    applier.removeContainers('Groups', []);
    expect(view.uniques()).toEqual([
      rule('robots', 'Other'),
      rule('description', 'Other'),
      'DocTypeRules.Groups.loose',
    ]);
  });

  it('does not remove a container that is not wanted any more when the structure has loaded', async () => {
    const { applier, structure } = setupContainers(page);
    applier.removeContainers('Groups', ['content']);

    applier.removeContainers('Groups', []);
    await structure.load();

    expect(structure.removeContainer).not.toHaveBeenCalled();
  });

  it('forgets a removed container when another document type replaced the structure', async () => {
    const { applier, view, structure } = setupContainers(page);
    applier.removeContainers('Groups', ['seo']);
    await structure.load();

    applier.removeContainers('Groups', []);
    structure.set(composition);
    // Back without its containers, so that only what was remembered could tell their properties.
    structure.set({ ...page, containers: [] });
    applier.removeContainers('Groups', ['seo']);

    expect(view.uniques()).toEqual([]);
  });

  it('marks the container and its groups as removed', async () => {
    const { applier, structure } = setupContainers(page);

    applier.removeContainers('Groups', ['seo']);
    expect(handleRemovedContainerRejections).not.toHaveBeenCalled();
    await structure.load();

    expect(handleRemovedContainerRejections).toHaveBeenCalled();
    expect(vi.mocked(markContainerRemoved).mock.calls).toEqual([['seo'], ['meta']]);
  });

  it('does nothing after destroy', async () => {
    const { applier, view, structure } = setupContainers(page);
    applier.removeContainers('Groups', ['content']);

    applier.destroy();
    view.writes = 0;
    const read = vi.spyOn(structure, 'getContentTypes');
    structure.set(page, composition);
    applier.removeContainers('Groups', ['seo']);
    await structure.load();

    expect(read).not.toHaveBeenCalled();
    expect(view.writes).toBe(0);
    expect(structure.removeContainer).not.toHaveBeenCalled();
  });

  it.each(['with.dot', 'with/slash', 'Loading', ''])('rejects the feature name "%s"', (feature) => {
    const { applier } = setupContainers(page);

    expect(() => applier.removeContainers(feature, ['content'])).toThrow(/feature name/);
  });

  it('set rejects a name with a slash too, which could be that of the containers of a feature', () => {
    const { applier, view } = setupContainers(page);

    expect(() => applier.set('Groups/containers', [{ propertyKey: 'title', view: false }])).toThrow(/feature name/);
    expect(view.uniques()).toEqual([]);
  });
});
