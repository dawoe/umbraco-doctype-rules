import { describe, expect, it, vi } from 'vitest';
import { RulesDraft } from './rules-draft.js';
import { RulesSaveCoordinator, type RulesStructure } from './rules-save-coordinator.js';
import { emptyRuleSet, type RuleSet, type SaveResult } from './types.js';

const unique = 'type-1';

const saved = (rules: RuleSet): SaveResult => ({ kind: 'saved', rules, warnings: [] });

const setup = (structure: RulesStructure | undefined = { properties: [], containerUniques: [], isElement: false }) => {
  const draft = new RulesDraft();
  const save = vi.fn(async (_unique: string, rules: RuleSet): Promise<SaveResult> => saved(rules));
  const notifyFailure = vi.fn();
  const options = {
    unique,
    draft,
    save,
    notifyFailure,
    getStructure: () => structure,
    localize: (key: string, ...args: string[]) => [key, ...args].join('|'),
    canRetry: vi.fn(() => true),
  };

  return { draft, save, notifyFailure, canRetry: options.canRetry, coordinator: new RulesSaveCoordinator(options) };
};

/** A save that answers when the test says so. */
const deferred = () => {
  let resolve!: (result: SaveResult) => void;
  const promise = new Promise<SaveResult>((r) => (resolve = r));
  return { promise, resolve };
};

describe('RulesSaveCoordinator', () => {
  it('saves nothing after a create without rules', async () => {
    const { coordinator, save } = setup();

    await coordinator.onCreated(unique);

    expect(save).not.toHaveBeenCalled();
  });

  it('saves once with the new unique after a create with rules', async () => {
    const { coordinator, draft, save } = setup();
    draft.setDocument({ a: 1 });

    await coordinator.onCreated('created');

    expect(save).toHaveBeenCalledTimes(1);
    expect(save).toHaveBeenCalledWith('created', { ...emptyRuleSet(), document: { a: 1 } });
    expect(draft.isDirty()).toBe(false);
  });

  it('ignores an update of another document type', async () => {
    const { coordinator, draft, save } = setup();
    draft.setDocument({ a: 1 });

    await coordinator.onUpdated('type-2');

    expect(save).not.toHaveBeenCalled();
    expect(draft.isDirty()).toBe(true);
  });

  it('saves changed rules after an update, and only once', async () => {
    const { coordinator, draft, save } = setup();
    draft.setDocument({ a: 1 });

    await coordinator.onUpdated(unique);
    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledTimes(1);
  });

  it('saves nothing while Umbraco reports no save (a rejected create or update)', async () => {
    const { draft, save } = setup();

    draft.setDocument({ a: 1 });
    await Promise.resolve();

    expect(save).not.toHaveBeenCalled();
    expect(draft.isDirty()).toBe(true);
  });

  it('sends the request in the same tick as the trigger, so a closing workspace cannot stop it', () => {
    const { coordinator, draft, save } = setup();
    draft.setDocument({ a: 1 });

    void coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledTimes(1);
  });

  it('reports a failed save once, keeps the draft and retries on the next save', async () => {
    const { coordinator, draft, save, notifyFailure } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });

    await coordinator.onUpdated(unique);

    expect(notifyFailure).toHaveBeenCalledTimes(1);
    expect(notifyFailure).toHaveBeenCalledWith('docTypeRules_saveFailed');
    expect(draft.getDocument()).toEqual({ a: 1 });
    expect(draft.isDirty()).toBe(true);

    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledTimes(2);
    expect(notifyFailure).toHaveBeenCalledTimes(1);
    expect(draft.isDirty()).toBe(false);
  });

  it('retries on the next update after the save that followed a create failed', async () => {
    const { coordinator, draft, save } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });

    await coordinator.onCreated(unique);
    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledTimes(2);
    expect(draft.isDirty()).toBe(false);
  });

  it.each<[SaveResult, string]>([
    [{ kind: 'notFound' }, 'docTypeRules_saveNotFound'],
    [{ kind: 'invalid', message: 'Unknown property.' }, 'docTypeRules_saveInvalid|Unknown property.'],
  ])('reports %o and keeps the draft dirty', async (result, message) => {
    const { coordinator, draft, save, notifyFailure } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce(result);

    await coordinator.onUpdated(unique);

    expect(notifyFailure.mock.calls).toEqual([[message]]);
    expect(draft.isDirty()).toBe(true);
  });

  it('treats a throwing save as a failed save', async () => {
    const { coordinator, draft, save, notifyFailure } = setup();
    draft.setDocument({ a: 1 });
    save.mockRejectedValueOnce(new Error('Boom'));

    await coordinator.onUpdated(unique);

    expect(notifyFailure).toHaveBeenCalledTimes(1);
    expect(draft.isDirty()).toBe(true);
  });

  it('does not ask to save again when the workspace has been left', async () => {
    const { coordinator, draft, save, notifyFailure, canRetry } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });
    canRetry.mockReturnValue(false);

    await coordinator.onUpdated(unique);

    expect(notifyFailure).toHaveBeenCalledWith('docTypeRules_saveFailedAfterLeaving');
  });

  it('does not overlap two saves in quick succession; the last edited state wins', async () => {
    const { coordinator, draft, save } = setup();
    const first = deferred();
    save.mockReturnValueOnce(first.promise);

    draft.setDocument({ a: 1 });
    void coordinator.onUpdated(unique);
    draft.setDocument({ a: 2 });
    const done = coordinator.onUpdated(unique);
    await Promise.resolve();
    expect(save).toHaveBeenCalledTimes(1);

    first.resolve(saved({ ...emptyRuleSet(), document: { a: 1 } }));
    await done;

    expect(save.mock.calls.map(([, rules]) => rules.document)).toEqual([{ a: 1 }, { a: 2 }]);
    expect(draft.getDocument()).toEqual({ a: 2 });
    expect(draft.isDirty()).toBe(false);
  });

  it('does not save again for a second trigger when nothing changed since', async () => {
    const { coordinator, draft, save } = setup();
    draft.setDocument({ a: 1 });

    void coordinator.onUpdated(unique);
    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledTimes(1);
  });

  it('does not report a failure that a waiting save makes good', async () => {
    const { coordinator, draft, save, notifyFailure } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });

    void coordinator.onUpdated(unique);
    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledTimes(2);
    expect(notifyFailure).not.toHaveBeenCalled();
    expect(draft.isDirty()).toBe(false);
  });

  it('keeps a change made during a save as unsaved', async () => {
    const { coordinator, draft, save } = setup();
    const running = deferred();
    save.mockReturnValueOnce(running.promise);
    draft.setDocument({ a: 1 });
    expect(coordinator.hasUnsavedChanges()).toBe(true);

    const done = coordinator.onUpdated(unique);
    expect(coordinator.hasUnsavedChanges()).toBe(false);
    draft.setDocument({ a: 2 });
    expect(coordinator.hasUnsavedChanges()).toBe(true);

    running.resolve(saved({ ...emptyRuleSet(), document: { a: 1 } }));
    await done;
    expect(save).toHaveBeenCalledTimes(1);
    expect(coordinator.hasUnsavedChanges()).toBe(true);
  });

  it('has unsaved changes again after a failed save', async () => {
    const { coordinator, draft, save } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });

    await coordinator.onUpdated(unique);

    expect(coordinator.hasUnsavedChanges()).toBe(true);
  });

  it('sends the sections under the keys of the saved structure', async () => {
    const { coordinator, draft, save } = setup({
      properties: [{ unique: 'old', alias: 'title' }],
      containerUniques: ['c1'],
      isElement: false,
    });
    draft.setProperty('new', 'title', { x: true });
    draft.setProperty('cancelled', 'other', { x: true });
    draft.setContainer('c1', { y: 1 });
    draft.setContainer('gone', { y: 1 });

    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledWith(unique, {
      ...emptyRuleSet(),
      properties: { old: { x: true } },
      containers: { c1: { y: 1 } },
    });
  });

  it('drops the document rules of an element type, which the server rejects', async () => {
    const { coordinator, draft, save } = setup({
      properties: [{ unique: 'p1', alias: 'title' }],
      containerUniques: [],
      isElement: true,
    });
    draft.setDocument({ a: 1 });
    draft.setProperty('p1', 'title', { x: true });

    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledWith(unique, { ...emptyRuleSet(), properties: { p1: { x: true } } });
  });

  it('drops nothing when the structure is not known', async () => {
    const draftOnly = setup();
    const coordinator = new RulesSaveCoordinator({
      unique,
      draft: draftOnly.draft,
      save: draftOnly.save,
      notifyFailure: draftOnly.notifyFailure,
      getStructure: () => undefined,
      localize: (key) => key,
      canRetry: () => true,
    });
    draftOnly.draft.setProperty('p1', 'title', { x: true });

    await coordinator.onUpdated(unique);

    expect(draftOnly.save).toHaveBeenCalledWith(unique, { ...emptyRuleSet(), properties: { p1: { x: true } } });
  });
});
