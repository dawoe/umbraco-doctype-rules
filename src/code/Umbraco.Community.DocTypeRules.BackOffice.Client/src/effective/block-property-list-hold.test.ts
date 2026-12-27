import { afterEach, describe, expect, it, vi } from 'vitest';
import { UmbArrayState, UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import { BLOCK_STRUCTURE_WAIT_LIMIT_MS, BlockPropertyListHold } from './block-property-list-hold.js';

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
  /** Like Umbraco's, which waits for the structure: does nothing and never answers. */
  stuck = false;
  /** Runs after every update, for what happens in between. */
  afterUpdate: () => void = () => {};
  /** What the guard held at every update. */
  heldAtUpdate: boolean[] = [];

  #guard: FakeGuard;

  constructor(guard: FakeGuard) {
    this.#guard = guard;
  }

  whenLoaded = () => this.#loaded;
  getContentTypes = () => this.#types.getValue();
  async updateProperty(type: string | null, property: string, change: Partial<Property>) {
    if (this.stuck) {
      await new Promise(() => {});
    }
    this.updates.push(property);
    this.heldAtUpdate.push(this.#guard.rules.some(({ unique }) => unique === HOLD.unique));
    const properties = this.getContentTypes()
      .find(({ unique }) => unique === type)!
      .properties.map((candidate) => (candidate.unique === property ? { ...candidate, ...change } : candidate));
    this.#types.updateOne(type!, { properties });
    this.afterUpdate();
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
  const variant = new UmbObjectState<{ culture: string } | undefined>({ culture: 'en' });
  /** The limits that count now; a cancelled one is gone. */
  const limits = new Set<() => void>();
  const hold = new BlockPropertyListHold(
    { propertyViewGuard: guard, structure, variantId: variant.asObservable() },
    (run) => deferred.push(run),
    (run) => {
      limits.add(run);
      return () => limits.delete(run);
    },
  );
  const reachLimit = () => [...limits].forEach((run) => run());
  const nextTask = () => deferred.splice(0).forEach((run) => run());
  /** Starts with a loaded structure and lets the first hold go. */
  const loaded = async () => {
    structure.set(block, composition);
    hold.start();
    structure.load();
    await microtasks();
    nextTask();
  };

  return { guard, structure, variant, hold, deferred, nextTask, loaded, limits, reachLimit };
};

describe('BlockPropertyListHold', () => {
  afterEach(() => void vi.restoreAllMocks());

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

  it('keeps it while the structure loads, until the limit', async () => {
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

  it('shows the properties after the limit when the structure never loads', async () => {
    const { guard, structure, hold, nextTask, reachLimit } = setup();
    structure.set(block);
    hold.start();
    await microtasks();
    expect(guard.rules).toEqual([HOLD]);

    reachLimit();
    nextTask();

    expect(guard.rules).toEqual([]);
    expect(structure.updates).toEqual([]);
  });

  it('repairs when the structure arrives after the limit', async () => {
    const { guard, structure, hold, nextTask, reachLimit, limits } = setup();
    structure.set(block);
    hold.start();
    reachLimit();
    nextTask();

    structure.set(block, composition);
    expect(guard.rules).toEqual([HOLD]);
    structure.load();
    await microtasks();

    expect([...structure.updates].sort()).toEqual(['extra', 'extra', 'teaser', 'teaser', 'title', 'title']);
    expect(structure.heldAtUpdate.every(Boolean)).toBe(true);
    expect(limits.size).toBe(0);
    nextTask();
    expect(guard.rules).toEqual([]);
  });

  it('a repair that does not finish releases after the limit', async () => {
    const { guard, structure, nextTask, reachLimit, loaded } = setup();
    await loaded();
    structure.stuck = true;
    structure.set(block);
    await microtasks();
    expect(guard.rules).toEqual([HOLD]);

    reachLimit();
    nextTask();
    expect(guard.rules).toEqual([]);

    // The next change gets a repair of its own.
    structure.stuck = false;
    structure.set(block, composition);
    expect(guard.rules).toEqual([HOLD]);
    await microtasks();
    nextTask();
    expect(guard.rules).toEqual([]);
    expect(structure.getContentTypes()).toEqual([block, composition]);
  });

  it('a repair on a structure that never loads changes nothing and releases after the limit', async () => {
    const { guard, structure, hold, nextTask, reachLimit } = setup();
    hold.start();
    reachLimit();
    nextTask();
    structure.set(block);
    await microtasks();

    reachLimit();
    nextTask();
    expect(guard.rules).toEqual([]);

    // The repair that was given up does not go on without the rule.
    structure.load();
    await microtasks();
    expect(structure.updates).toEqual([]);
  });

  it('a second structure change during a repair is ignored and released once', async () => {
    const { guard, structure, deferred, nextTask, loaded, limits } = setup();
    await loaded();
    structure.set(block);
    structure.set(block, composition);
    expect(limits.size).toBe(1);
    await microtasks();
    // Also between the last change and the release.
    structure.set(composition, block);
    await microtasks();

    expect(guard.rules).toEqual([HOLD]);
    expect(deferred).toHaveLength(1);
    nextTask();
    expect(guard.rules).toEqual([]);
    expect(deferred).toEqual([]);
  });

  it('keeps a description that changes during a repair', async () => {
    const { structure, loaded } = setup();
    await loaded();
    const changed = { ...block, properties: [block.properties[0], { unique: 'teaser', description: 'New' }] };
    // After the first change of the repair, so before it comes to the teaser.
    structure.afterUpdate = () => {
      structure.afterUpdate = () => {};
      const [title] = structure.getContentTypes()[0].properties;
      structure.set({ ...changed, properties: [title, changed.properties[1]] });
    };

    structure.set(block);
    await microtasks();

    expect(structure.getContentTypes()).toEqual([changed]);
  });

  it('does not undo a description that changes while it is marked', async () => {
    const { structure, loaded } = setup();
    await loaded();
    const changed = { ...block, properties: [{ unique: 'title', description: 'New title' }, block.properties[1]] };
    structure.afterUpdate = () => {
      structure.afterUpdate = () => {};
      structure.set(changed);
    };

    structure.set(block);
    await microtasks();

    expect(structure.getContentTypes()).toEqual([changed]);
  });

  it('repairs when the variant of the block changes', async () => {
    const { guard, structure, variant, nextTask, loaded } = setup();
    await loaded();

    variant.setValue({ culture: 'da' });
    expect(guard.rules).toEqual([HOLD]);
    await microtasks();
    nextTask();

    expect([...structure.updates].sort()).toEqual(['extra', 'extra', 'teaser', 'teaser', 'title', 'title']);
    expect(guard.rules).toEqual([]);
  });

  it('warns when a repair fails, but not when the block closed during it', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    const open = setup();
    await open.loaded();
    open.structure.afterUpdate = () => {
      throw new Error('refused');
    };
    open.structure.set(block);
    await microtasks();
    open.nextTask();
    expect(warn).toHaveBeenCalledTimes(1);
    expect(open.guard.rules).toEqual([]);

    warn.mockClear();
    const closed = setup();
    await closed.loaded();
    closed.structure.afterUpdate = () => {
      closed.hold.destroy();
      throw new Error('destroyed');
    };
    closed.structure.set(block);
    await microtasks();

    expect(warn).not.toHaveBeenCalled();
    expect(closed.deferred).toEqual([]);
  });

  it('destroy cancels the limit', () => {
    const { hold, limits } = setup();
    hold.start();
    expect(limits.size).toBe(1);

    hold.destroy();

    expect(limits.size).toBe(0);
  });

  it('waits ten seconds at most by default', () => {
    vi.useFakeTimers();
    try {
      const guard = new FakeGuard();
      const structure = new FakeStructure(guard);
      const variantId = new UmbObjectState(undefined).asObservable();
      new BlockPropertyListHold({ propertyViewGuard: guard, structure, variantId }).start();

      expect(BLOCK_STRUCTURE_WAIT_LIMIT_MS).toBe(10_000);
      vi.advanceTimersByTime(BLOCK_STRUCTURE_WAIT_LIMIT_MS - 1);
      expect(guard.rules).toEqual([HOLD]);
      vi.advanceTimersByTime(1);
      vi.runOnlyPendingTimers();
      expect(guard.rules).toEqual([]);
    } finally {
      vi.useRealTimers();
    }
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
