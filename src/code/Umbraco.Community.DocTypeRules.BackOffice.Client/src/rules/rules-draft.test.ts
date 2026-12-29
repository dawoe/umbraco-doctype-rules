import { describe, expect, it, vi } from 'vitest';
import { propertyKeyReferences, type PropertyKeyReference } from './property-key-references.js';
import { RulesDraft } from './rules-draft.js';
import { emptyRuleSet, type RuleSet } from './types.js';

const stored = (): RuleSet =>
  ({
    schemaVersion: 1,
    document: { a: 1, newerMember: { deep: [1, 2] } },
    properties: { p1: { x: true, newerMember: 'kept' } },
    containers: { c1: { y: 1 } },
    newerSection: { kept: true },
  }) as RuleSet;

const loaded = (rules = stored()) => {
  const draft = new RulesDraft();
  draft.load(rules);
  return draft;
};

describe('RulesDraft', () => {
  it('starts clean and empty', () => {
    const draft = new RulesDraft();

    expect(draft.isDirty()).toBe(false);
    expect(draft.get()).toEqual(emptyRuleSet());
  });

  it('is clean after loading and dirty after a change', () => {
    const draft = loaded();
    expect(draft.isDirty()).toBe(false);

    draft.setDocument({ a: 2 });
    expect(draft.isDirty()).toBe(true);
  });

  it('is clean again when a value is set back', () => {
    const draft = loaded();

    draft.setDocument({ a: 2 });
    draft.setDocument({ a: 1 });
    draft.setProperty('p2', 'two', { x: true });
    draft.setProperty('p2', 'two', { x: undefined });

    expect(draft.isDirty()).toBe(false);
  });

  it('ignores the order of members', () => {
    const draft = loaded();

    draft.setDocument({ newerMember: undefined });
    draft.setDocument({ a: undefined });
    draft.setDocument({ newerMember: { deep: [1, 2] } });
    draft.setDocument({ a: 1 });

    expect(Object.keys(draft.getDocument())).toEqual(['newerMember', 'a']);
    expect(draft.isDirty()).toBe(false);
  });

  it('merges a partial into a section and leaves the other members', () => {
    const draft = loaded();

    draft.setProperty('p1', 'one', { x: false });
    draft.setContainer('c1', { z: 2 });

    expect(draft.getProperty('p1')).toEqual({ x: false, newerMember: 'kept' });
    expect(draft.getContainer('c1')).toEqual({ y: 1, z: 2 });
  });

  it('removes a section that has no members left', () => {
    const draft = loaded();

    draft.setProperty('p1', 'one', { x: undefined, newerMember: undefined });
    draft.setProperty('p2', 'two', {});
    draft.setContainer('c1', { y: undefined });

    expect(draft.get().properties).toEqual({});
    expect(draft.get().containers).toEqual({});
  });

  it('gives an empty section for something without rules', () => {
    expect(loaded().getProperty('other')).toEqual({});
    expect(loaded().getContainer('other')).toEqual({});
  });

  it('hands out copies', () => {
    const draft = loaded();

    draft.get().document.a = 9;
    draft.getDocument().a = 9;
    (draft.getProperty('p1') as { x: unknown }).x = 9;

    expect(draft.get()).toEqual(stored());
  });

  it('reports every change', () => {
    const onChange = vi.fn();
    const draft = new RulesDraft(onChange);

    draft.load(stored());
    draft.setDocument({ a: 2 });

    expect(onChange).toHaveBeenCalledTimes(2);
  });

  it('keeps members it does not know through a change and a save', () => {
    const draft = loaded();

    draft.setDocument({ a: 2 });
    expect(draft.get()).toEqual({ ...stored(), document: { a: 2, newerMember: { deep: [1, 2] } } });

    draft.markSaved(draft.get());
    expect(draft.get()).toEqual({ ...stored(), document: { a: 2, newerMember: { deep: [1, 2] } } });
    expect(draft.isDirty()).toBe(false);
  });

  it('takes over what the server stored', () => {
    const draft = loaded();
    draft.setDocument({ a: 2 });

    draft.markSaved({ ...stored(), document: { a: 2, normalized: true } });

    expect(draft.getDocument()).toEqual({ a: 2, normalized: true });
    expect(draft.isDirty()).toBe(false);
  });

  it('keeps a change made while the save was running, and stays dirty', () => {
    const draft = loaded();
    draft.setDocument({ a: 2 });
    const sent = draft.get();
    draft.setDocument({ a: 3 });

    draft.markSaved(sent, sent);

    expect(draft.getDocument().a).toBe(3);
    expect(draft.isDirty()).toBe(true);
    draft.setDocument({ a: 2 });
    expect(draft.isDirty()).toBe(false);
  });

  it('clears the document section', () => {
    const draft = loaded();

    draft.clearDocument();

    expect(draft.getDocument()).toEqual({});
  });
});

describe('RulesDraft.refresh', () => {
  const elsewhere = (): RuleSet => ({ ...stored(), document: { a: 'elsewhere' } });

  it('takes over rules that changed elsewhere when nothing was edited', () => {
    const draft = loaded();

    expect(draft.refresh(elsewhere())).toBe('loaded');
    expect(draft.get()).toEqual(elsewhere());
    expect(draft.isDirty()).toBe(false);
  });

  it('keeps edits and compares them with the changed rules from then on', () => {
    const draft = loaded();
    draft.setDocument({ a: 2 });

    expect(draft.refresh(elsewhere())).toBe('conflict');
    expect(draft.getDocument().a).toBe(2);
    expect(draft.isDirty()).toBe(true);

    draft.setDocument({ a: 'elsewhere', newerMember: undefined });
    expect(draft.isDirty()).toBe(false);
  });

  it('reports no change when the server still has the same rules', () => {
    const draft = loaded();
    draft.setDocument({ a: 2 });

    expect(draft.refresh(stored())).toBe('unchanged');
    expect(draft.isDirty()).toBe(true);
  });
});

describe('RulesDraft.rekey', () => {
  it('keeps the sections of properties and containers that are present', () => {
    const draft = loaded();

    draft.rekey([{ unique: 'p1', alias: 'one' }], ['c1']);

    expect(draft.isDirty()).toBe(false);
  });

  it('moves a section to the property that has its alias', () => {
    const draft = new RulesDraft();
    draft.setProperty('new', 'title', { x: true });

    draft.rekey([{ unique: 'old', alias: 'title' }], []);

    expect(draft.get().properties).toEqual({ old: { x: true } });
  });

  it('lets the section edited last win when two end up on one property', () => {
    const replaced = loaded({ ...emptyRuleSet(), properties: { old: { x: 'stored' } } });
    replaced.setProperty('new', 'title', { x: 'latest' });
    replaced.rekey([{ unique: 'old', alias: 'title' }], []);
    expect(replaced.get().properties).toEqual({ old: { x: 'latest' } });

    const neverStored = new RulesDraft();
    neverStored.setProperty('first', 'title', { x: 'outdated' });
    neverStored.setProperty('second', 'title', { x: 'latest' });
    neverStored.rekey([{ unique: 'second', alias: 'title' }], []);
    expect(neverStored.get().properties).toEqual({ second: { x: 'latest' } });
  });

  it('uses the latest alias of a property whose alias changed after its rules were set', () => {
    const draft = new RulesDraft();
    draft.setProperty('new', '', { x: true });

    draft.noteAliases([{ unique: 'new', alias: 'title' }]);
    draft.rekey([{ unique: 'old', alias: 'title' }], []);

    expect(draft.get().properties).toEqual({ old: { x: true } });
  });

  it('drops sections of properties and containers that are gone', () => {
    const draft = loaded();
    draft.setProperty('p2', 'two', { x: true });

    draft.rekey([{ unique: 'p3', alias: 'three' }], ['c2']);

    expect(draft.get().properties).toEqual({});
    expect(draft.get().containers).toEqual({});
  });
});

describe('RulesDraft held property', () => {
  const stored = (): RuleSet => ({ ...emptyRuleSet(), properties: { p: { a: 1, b: 2 } } });
  const loaded = () => {
    const draft = new RulesDraft();
    draft.load(stored());
    return draft;
  };

  it('puts the rules back when the edit is cancelled', () => {
    const draft = loaded();
    draft.holdProperty('p');
    draft.setProperty('p', 'title', { a: 9, b: undefined, c: 3 });

    draft.restoreProperty('p');

    expect(draft.getProperty('p')).toEqual({ a: 1, b: 2 });
    expect(draft.isDirty()).toBe(false);
  });

  it('removes the rules of a property that had none', () => {
    const draft = loaded();
    draft.holdProperty('new');
    draft.setProperty('new', '', { a: 1 });

    draft.restoreProperty('new');

    expect(draft.get().properties).toEqual(stored().properties);
  });

  it('keeps an earlier edit that was submitted, with its alias', () => {
    const draft = loaded();
    draft.holdProperty('client-id');
    draft.setProperty('client-id', 'title', { a: 1 });
    draft.releaseProperty('client-id');
    draft.holdProperty('client-id');
    draft.setProperty('client-id', 'renamed', { a: 2 });

    draft.restoreProperty('client-id');
    draft.rekey([{ unique: 'server', alias: 'title' }], []);

    expect(draft.get().properties).toEqual({ server: { a: 1 } });
  });

  it('keeps the edits when the edit is submitted', () => {
    const draft = loaded();
    draft.holdProperty('p');
    draft.setProperty('p', 'title', { a: 9 });

    draft.releaseProperty('p');
    draft.restoreProperty('p');

    expect(draft.getProperty('p')).toEqual({ a: 9, b: 2 });
  });

  it('leaves rules alone that only the server changed while they were held', () => {
    const draft = loaded();
    draft.holdProperty('p');
    draft.refresh({ ...emptyRuleSet(), properties: { p: { a: 5 } } });

    draft.restoreProperty('p');

    expect(draft.getProperty('p')).toEqual({ a: 5 });
  });

  it('finds the rules of a new property by the alias it got after they were set', () => {
    const draft = loaded();
    draft.holdProperty('client-id');
    draft.setProperty('client-id', '', { a: 1 });
    draft.releaseProperty('client-id');

    draft.noteAliases([{ unique: 'client-id', alias: 'title' }]);
    draft.rekey([{ unique: 'server', alias: 'title' }], []);

    expect(draft.get().properties).toEqual({ server: { a: 1 } });
  });
});

describe('RulesDraft key references', () => {
  const reference = (member = 'trigger'): PropertyKeyReference => ({
    read: (section) => (typeof section[member] === 'string' ? [section[member]] : []),
    rewrite: vi.fn((section, map) => ({ ...section, [member]: map.get(section[member] as string) ?? section[member] })),
  });
  const pointing = (...references: PropertyKeyReference[]) =>
    new RulesDraft(() => {}, references.length ? references : [reference()]);

  it('rewrites a key of an unsaved property that has no rules itself', () => {
    const draft = pointing();
    draft.noteAliases([{ unique: 'new', alias: 'title' }]);
    draft.setProperty('p1', 'one', { trigger: 'new' });

    draft.rekey(
      [
        { unique: 'p1', alias: 'one' },
        { unique: 'server', alias: 'title' },
      ],
      [],
    );

    expect(draft.get().properties).toEqual({ p1: { trigger: 'server' } });
  });

  it('uses the latest alias of that property', () => {
    const draft = pointing();
    draft.noteAliases([{ unique: 'new', alias: '' }]);
    draft.setProperty('p1', 'one', { trigger: 'new' });
    draft.noteAliases([{ unique: 'new', alias: 'title' }]);

    draft.rekey(
      [
        { unique: 'p1', alias: 'one' },
        { unique: 'server', alias: 'title' },
      ],
      [],
    );

    expect(draft.getProperty('p1')).toEqual({ trigger: 'server' });
  });

  it('rewrites in a section that itself moves to another key', () => {
    const draft = pointing();
    draft.noteAliases([
      { unique: 'new-controlled', alias: 'subtitle' },
      { unique: 'new-trigger', alias: 'title' },
    ]);
    draft.setProperty('new-controlled', 'subtitle', { trigger: 'new-trigger' });

    draft.rekey(
      [
        { unique: 'controlled', alias: 'subtitle' },
        { unique: 'trigger', alias: 'title' },
      ],
      [],
    );

    expect(draft.get().properties).toEqual({ controlled: { trigger: 'trigger' } });
  });

  it('leaves the key of a property that is still there', () => {
    const draft = pointing();
    draft.noteAliases([{ unique: 'p2', alias: 'two' }]);
    draft.setProperty('p1', 'one', { trigger: 'p2' });

    draft.rekey(
      [
        { unique: 'p1', alias: 'one' },
        { unique: 'p2', alias: 'two' },
        { unique: 'other', alias: 'two' },
      ],
      [],
    );

    expect(draft.getProperty('p1')).toEqual({ trigger: 'p2' });
  });

  it('leaves a key it does not know, and one whose alias is gone', () => {
    const draft = pointing();
    draft.noteAliases([{ unique: 'removed', alias: 'gone' }]);
    draft.setProperty('p1', 'one', { trigger: 'unknown' });
    draft.setProperty('p2', 'two', { trigger: 'removed' });

    draft.rekey(
      [
        { unique: 'p1', alias: 'one' },
        { unique: 'p2', alias: 'two' },
      ],
      [],
    );

    expect(draft.get().properties).toEqual({ p1: { trigger: 'unknown' }, p2: { trigger: 'removed' } });
  });

  it('runs every registered reference', () => {
    const draft = pointing(reference('trigger'), reference('other'));
    draft.noteAliases([
      { unique: 'a', alias: 'first' },
      { unique: 'b', alias: 'second' },
    ]);
    draft.setProperty('p1', 'one', { trigger: 'a', other: 'b' });

    draft.rekey(
      [
        { unique: 'p1', alias: 'one' },
        { unique: 'A', alias: 'first' },
        { unique: 'B', alias: 'second' },
      ],
      [],
    );

    expect(draft.getProperty('p1')).toEqual({ trigger: 'A', other: 'B' });
  });

  it('remembers aliases after load', () => {
    const draft = pointing();
    draft.noteAliases([{ unique: 'new', alias: 'title' }]);
    draft.load({ ...emptyRuleSet(), properties: { p1: { trigger: 'new' } } });

    draft.rekey(
      [
        { unique: 'p1', alias: 'one' },
        { unique: 'server', alias: 'title' },
      ],
      [],
    );

    expect(draft.getProperty('p1')).toEqual({ trigger: 'server' });
  });

  it('does not call rewrite when nothing maps', () => {
    const trigger = reference();
    const draft = pointing(trigger);
    draft.noteAliases([{ unique: 'new', alias: 'title' }]);
    draft.setProperty('p1', 'one', { trigger: 'p1' });

    draft.rekey(
      [
        { unique: 'p1', alias: 'one' },
        { unique: 'server', alias: 'title' },
      ],
      [],
    );

    expect(trigger.rewrite).not.toHaveBeenCalled();
  });

  it('does not make a clean draft dirty', () => {
    const draft = pointing();
    draft.noteAliases([
      { unique: 'p1', alias: 'one' },
      { unique: 'p2', alias: 'two' },
    ]);
    draft.load({ ...emptyRuleSet(), properties: { p1: { trigger: 'p2' } } });

    draft.rekey(
      [
        { unique: 'p1', alias: 'one' },
        { unique: 'p2', alias: 'two' },
      ],
      [],
    );

    expect(draft.isDirty()).toBe(false);
  });

  it('a reference to a deleted property is not pointed at a property that later takes its alias', () => {
    const draft = pointing();
    const one = { unique: 'p1', alias: 'one' };
    draft.noteAliases([one, { unique: 'deleted', alias: 'title' }]);
    draft.setProperty('p1', 'one', { trigger: 'deleted' });

    draft.rekey([one], []);
    draft.noteAliases([one, { unique: 'later', alias: 'title' }]);
    draft.rekey([one, { unique: 'later', alias: 'title' }], []);

    expect(draft.getProperty('p1')).toEqual({ trigger: 'deleted' });
  });

  it('follows a property that was removed and added again in one save, and keeps following it afterwards', () => {
    const draft = pointing();
    const one = { unique: 'p1', alias: 'one' };
    draft.noteAliases([one, { unique: 'old', alias: 'title' }]);
    draft.noteAliases([one, { unique: 'new', alias: 'title' }]);
    draft.setProperty('p1', 'one', { trigger: 'new' });

    draft.rekey([one, { unique: 'old', alias: 'title' }], []);
    expect(draft.getProperty('p1')).toEqual({ trigger: 'old' });

    draft.rekey([one, { unique: 'newest', alias: 'title' }], []);
    expect(draft.getProperty('p1')).toEqual({ trigger: 'newest' });
  });
});

describe('RulesDraft with the key references of the package', () => {
  it('a "show only when" rule on an unsaved property follows its unsaved trigger to the key it gets', () => {
    const draft = new RulesDraft();
    draft.noteAliases([
      { unique: 'new-controlled', alias: 'subtitle' },
      { unique: 'new-trigger', alias: 'title' },
    ]);
    draft.setProperty('new-controlled', 'subtitle', {
      other: 1,
      showWhen: [{ trigger: 'new-trigger', comparison: 'equals', value: 'abc' }],
    });

    draft.rekey(
      [
        { unique: 'controlled', alias: 'subtitle' },
        { unique: 'trigger', alias: 'title' },
      ],
      [],
    );

    expect(draft.get().properties).toEqual({
      controlled: { other: 1, showWhen: [{ trigger: 'trigger', comparison: 'equals', value: 'abc' }] },
    });
  });

  it('a "mandatory when" rule on an unsaved property follows its unsaved trigger to the key it gets', () => {
    const draft = new RulesDraft();
    draft.noteAliases([
      { unique: 'new-controlled', alias: 'subtitle' },
      { unique: 'new-trigger', alias: 'title' },
    ]);
    draft.setProperty('new-controlled', 'subtitle', { mandatoryWhen: [{ trigger: 'new-trigger', comparison: 'isEmpty' }] });

    draft.rekey(
      [
        { unique: 'controlled', alias: 'subtitle' },
        { unique: 'trigger', alias: 'title' },
      ],
      [],
    );

    expect(draft.get().properties).toEqual({
      controlled: { mandatoryWhen: [{ trigger: 'trigger', comparison: 'isEmpty' }] },
    });
  });

  describe('when a trigger is deleted', () => {
    const condition = (trigger: string) => ({ trigger, comparison: 'equals', value: 'abc' });
    const one = { unique: 'p1', alias: 'one' };
    const trigger = { unique: 'trigger', alias: 'title' };
    const opened = (section: Record<string, unknown>) => {
      const draft = new RulesDraft();
      draft.load({ ...emptyRuleSet(), properties: { p1: section } });
      draft.noteAliases([one, trigger]);
      return draft;
    };

    it('drops the condition and keeps the rest of the section, and is clean like the server', () => {
      const draft = opened({ other: 1, showWhen: [condition('trigger')] });

      draft.rekey([one], []);

      expect(draft.get().properties).toEqual({ p1: { other: 1 } });
      expect(draft.isDirty()).toBe(false);
    });

    it('drops a "mandatory when" rule and leaves a "show only when" rule with another trigger', () => {
      const draft = opened({ mandatoryWhen: [condition('trigger')], showWhen: [condition('other')] });
      draft.noteAliases([{ unique: 'other', alias: 'other' }]);

      draft.rekey([one, { unique: 'other', alias: 'other' }], []);

      expect(draft.get().properties).toEqual({ p1: { showWhen: [condition('other')] } });
      expect(draft.isDirty()).toBe(false);
    });

    it('drops it from an edited section too, and only the edit is left to save', () => {
      const draft = opened({ other: 1, showWhen: [condition('trigger')] });
      draft.setProperty('p1', 'one', { other: 2 });

      draft.rekey([one], []);

      expect(draft.get().properties).toEqual({ p1: { other: 2 } });
      expect(draft.isDirty()).toBe(true);
    });

    it('has no section left when the condition was all there was', () => {
      const draft = opened({ showWhen: [condition('trigger')] });

      draft.rekey([one], []);

      expect(draft.get().properties).toEqual({});
      expect(draft.isDirty()).toBe(false);
    });

    it('keeps a condition on a trigger it never saw, as on a composition', () => {
      const draft = opened({ showWhen: [condition('of-composition')] });

      draft.rekey([one], []);

      expect(draft.getProperty('p1')).toEqual({ showWhen: [condition('of-composition')] });
      expect(draft.isDirty()).toBe(false);
    });

    it('follows a trigger that was removed and added again with the same alias', () => {
      const draft = opened({ showWhen: [condition('trigger')] });
      draft.noteAliases([one, { unique: 'again', alias: 'title' }]);

      draft.rekey([one, { unique: 'again', alias: 'title' }], []);

      expect(draft.getProperty('p1')).toEqual({ showWhen: [condition('again')] });
    });
  });

  const references = propertyKeyReferences.filter(
    (reference) => reference.read({ showWhen: [{ trigger: 'a' }] }).length > 0,
  );

  it('has one reference for "show only when", which reads every trigger', () => {
    expect(references).toHaveLength(1);
    expect(references[0]!.read({ showWhen: [{ trigger: 'a' }, { trigger: 'b' }] })).toEqual(['a', 'b']);
  });

  it('rewrites into a new section and leaves the given one alone', () => {
    const section = { showWhen: [{ trigger: 'a' }, { trigger: 'b' }] };

    expect(references[0]!.rewrite(section, new Map([['a', 'A']]))).toEqual({
      showWhen: [{ trigger: 'A' }, { trigger: 'b' }],
    });
    expect(section).toEqual({ showWhen: [{ trigger: 'a' }, { trigger: 'b' }] });
  });

  it('removes the conditions on the given triggers and leaves the given section alone', () => {
    const section = { x: 1, showWhen: [{ trigger: 'a' }, { trigger: 'b' }] };

    expect(references[0]!.remove!(section, new Set(['a']))).toEqual({ x: 1, showWhen: [{ trigger: 'b' }] });
    expect(references[0]!.remove!(section, new Set(['a', 'b']))).toStrictEqual({ x: 1 });
    expect(references[0]!.remove!(section, new Set(['c']))).toBe(section);
    expect(section).toEqual({ x: 1, showWhen: [{ trigger: 'a' }, { trigger: 'b' }] });
  });

  it.each([{ x: 1 }, { showWhen: null }, { showWhen: 'a' }, { showWhen: [null] }, { showWhen: [{ comparison: 'equals' }] }])(
    'leaves %j as it is',
    (section) => {
      expect(references[0]!.read(section)).toEqual([]);
      expect(references[0]!.rewrite(section, new Map([['a', 'A']]))).toBe(section);
      expect(references[0]!.remove!(section, new Set(['a']))).toBe(section);
    },
  );
});
