import { describe, expect, it } from 'vitest';
import { UmbArrayState } from '@umbraco-cms/backoffice/observable-api';
import { BlockPropertyListHold } from './block-property-list-hold.js';

type Property = { unique: string; description?: string | null };
type ContentType = { unique: string; properties: Property[] };
type Rule = { unique: string; permitted: boolean };

const HOLD = { unique: 'DocTypeRules.BlockStructure', permitted: false };

/** Like Umbraco's guard manager, which throws when it is used after it was destroyed. */
class FakeGuard {
  rules: Rule[] = [];
  destroyed = false;

  addRule(rule: Rule) {
    this.#check();
    this.rules = [...this.rules.filter(({ unique }) => unique !== rule.unique), rule];
  }
  removeRule(unique: string) {
    this.#check();
    this.rules = this.rules.filter((rule) => rule.unique !== unique);
  }
  #check() {
    if (this.destroyed) {
      throw new Error('The guard is destroyed.');
    }
  }
}

/** Umbraco's structure manager as far as the hold uses it: the state is the real one. */
class FakeStructure {
  #types = new UmbArrayState<ContentType>([], (type) => type.unique);
  #load!: (value: boolean) => void;
  #fail!: (reason: Error) => void;
  #loaded = new Promise<boolean>((resolve, reject) => {
    this.#load = resolve;
    this.#fail = reject;
  });
  contentTypes = this.#types.asObservable();
  updates: string[] = [];
  /** What the guard held at every update. */
  heldAtUpdate: boolean[] = [];

  #guard: FakeGuard;

  constructor(guard: FakeGuard) {
    this.#guard = guard;
  }

  whenLoaded = () => this.#loaded;
  getContentTypes = () => this.#types.getValue();
  async updateProperty(type: string | null, property: string, change: Partial<Property>) {
    this.updates.push(property);
    this.heldAtUpdate.push(this.#guard.rules.some(({ unique }) => unique === HOLD.unique));
    const properties = this.getContentTypes()
      .find(({ unique }) => unique === type)!
      .properties.map((candidate) => (candidate.unique === property ? { ...candidate, ...change } : candidate));
    this.#types.updateOne(type!, { properties });
  }
  set(...types: ContentType[]) {
    this.#types.setValue(types);
  }
  load = () => this.#load(true);
  fail = () => this.#fail(new Error('not loaded'));
}

const block: ContentType = {
  unique: 'block',
  properties: [{ unique: 'title', description: 'The title' }, { unique: 'teaser', description: null }],
};
const composition: ContentType = { unique: 'composition', properties: [{ unique: 'extra' }] };

const microtasks = async () => {
  for (let i = 0; i < 50; i++) {
    await Promise.resolve();
  }
};

const setup = () => {
  const deferred: Array<() => void> = [];
  const guard = new FakeGuard();
  const structure = new FakeStructure(guard);
  const hold = new BlockPropertyListHold({ propertyViewGuard: guard, structure }, (run) => deferred.push(run));
  const nextTask = () => deferred.splice(0).forEach((run) => run());
  /** Starts with a loaded structure and lets the first hold go. */
  const loaded = async () => {
    structure.set(block, composition);
    hold.start();
    structure.load();
    await microtasks();
    nextTask();
  };

  return { guard, structure, hold, deferred, nextTask, loaded };
};

describe('BlockPropertyListHold', () => {
  it('adds the rule at start', () => {
    const { guard, hold } = setup();

    hold.start();

    expect(guard.rules).toEqual([HOLD]);
  });

  it('removes it one task after the structure has loaded', async () => {
    const { guard, structure, hold, nextTask } = setup();
    hold.start();

    structure.load();
    await microtasks();
    expect(guard.rules).toEqual([HOLD]);
    nextTask();

    expect(guard.rules).toEqual([]);
    expect(structure.updates).toEqual([]);
  });

  it('removes it when loading the structure fails', async () => {
    const { guard, structure, hold, nextTask } = setup();
    hold.start();

    structure.fail();
    await microtasks();
    nextTask();

    expect(guard.rules).toEqual([]);
  });

  it('keeps it while the structure loads, however long', async () => {
    const { guard, structure, hold, deferred } = setup();
    hold.start();

    structure.set(block);
    await microtasks();
    structure.set(block, composition);
    await microtasks();

    expect(deferred).toEqual([]);
    expect(guard.rules).toEqual([HOLD]);
    expect(structure.updates).toEqual([]);
  });

  it('a later change of the content types holds, touches every property twice and releases', async () => {
    const { guard, structure, deferred, nextTask, loaded } = setup();
    await loaded();

    structure.set({ ...block, properties: [...block.properties, { unique: 'new' }] }, composition);
    expect(guard.rules).toEqual([HOLD]);
    await microtasks();

    expect([...structure.updates].sort()).toEqual(['extra', 'extra', 'new', 'new', 'teaser', 'teaser', 'title', 'title']);
    expect(structure.heldAtUpdate.every(Boolean)).toBe(true);
    expect(guard.rules).toEqual([HOLD]);
    expect(deferred).toHaveLength(1);
    nextTask();
    expect(guard.rules).toEqual([]);

    // Its own changes do not start another repair, the next one does.
    await microtasks();
    expect(deferred).toEqual([]);
    structure.set(block, composition);
    expect(guard.rules).toEqual([HOLD]);
  });

  it('the descriptions are unchanged after a repair', async () => {
    const { structure, nextTask, loaded } = setup();
    await loaded();
    const seen = new Set<string | null | undefined>();
    structure.contentTypes.subscribe((types) =>
      types.forEach(({ properties }) => properties.forEach(({ description }) => seen.add(description))),
    );

    structure.set(composition, block);
    await microtasks();
    nextTask();

    expect(structure.getContentTypes()).toEqual([composition, block]);
    // They did change in between, or Umbraco's list would not run.
    expect(seen.size).toBeGreaterThan(3);
  });

  it('destroy removes the rule and a later structure change does nothing', async () => {
    const { guard, structure, hold, deferred, loaded } = setup();
    await loaded();
    structure.set(block);
    expect(guard.rules).toEqual([HOLD]);

    hold.destroy();
    expect(guard.rules).toEqual([]);
    guard.destroyed = true;
    const updates = structure.updates.length;
    await microtasks();
    structure.set(block, composition);
    await microtasks();

    expect(structure.updates).toHaveLength(updates);
    expect(deferred).toEqual([]);
  });

  it('leaves a destroyed guard alone when the structure loads or the task runs after destroy', async () => {
    const first = setup();
    first.hold.start();
    first.hold.destroy();
    first.guard.destroyed = true;
    first.structure.load();
    await microtasks();
    expect(first.deferred).toEqual([]);

    const second = setup();
    second.hold.start();
    second.structure.load();
    await microtasks();
    second.hold.destroy();
    second.guard.destroyed = true;
    expect(() => second.nextTask()).not.toThrow();
  });
});
