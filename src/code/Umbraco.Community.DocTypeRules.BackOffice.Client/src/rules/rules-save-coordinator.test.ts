import { describe, expect, it, vi } from 'vitest';
import { RulesDraft } from './rules-draft.js';
import { RulesSaveCoordinator, type RulesStructure } from './rules-save-coordinator.js';
import { emptyRuleSet, type LoadResult, type RuleSet, type SaveResult } from './types.js';

const unique = 'type-1';

const saved = (rules: RuleSet): SaveResult => ({ kind: 'saved', rules, warnings: [] });

const setup = (structure: RulesStructure | undefined = { properties: [], containerUniques: [], isElement: false }) => {
  const draft = new RulesDraft();
  const save = vi.fn(async (_unique: string, rules: RuleSet): Promise<SaveResult> => saved(rules));
  const load = vi.fn(async (): Promise<LoadResult> => ({ kind: 'loaded', rules: emptyRuleSet(), warnings: [] }));
  const notifyFailure = vi.fn();
  const dismiss = vi.fn();
  const notifySaveFailure = vi.fn((_message: string) => dismiss);
  const notifyWarning = vi.fn();
  const options = {
    unique,
    draft,
    save,
    load,
    notifyFailure,
    notifySaveFailure,
    notifyWarning,
    getStructure: vi.fn((): RulesStructure | undefined => structure),
    localize: (key: string, ...args: string[]) => [key, ...args].join('|'),
    canRetry: vi.fn(() => true),
    closesOnSave: vi.fn(() => false),
    refreshWarnings: vi.fn(),
  };

  return { ...options, dismiss, coordinator: new RulesSaveCoordinator(options) };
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
    const { coordinator, draft, save, notifySaveFailure } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });

    await coordinator.onUpdated(unique);

    expect(notifySaveFailure).toHaveBeenCalledTimes(1);
    expect(notifySaveFailure).toHaveBeenCalledWith('docTypeRules_saveFailed|docTypeRules_unnamedDocumentType');
    expect(draft.getDocument()).toEqual({ a: 1 });
    expect(draft.isDirty()).toBe(true);

    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledTimes(2);
    expect(notifySaveFailure).toHaveBeenCalledTimes(1);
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
    [{ kind: 'notFound' }, 'docTypeRules_saveNotFound|docTypeRules_unnamedDocumentType'],
    [{ kind: 'invalid', message: 'Unknown property.' }, 'docTypeRules_saveInvalid|docTypeRules_unnamedDocumentType|Unknown property.'],
  ])('reports %o and keeps the draft dirty', async (result, message) => {
    const { coordinator, draft, save, notifyFailure, notifySaveFailure } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce(result);

    await coordinator.onUpdated(unique);

    expect(notifySaveFailure.mock.calls).toEqual([[message]]);
    expect(notifyFailure).not.toHaveBeenCalled();
    expect(draft.isDirty()).toBe(true);
  });

  it('treats a throwing save as a failed save', async () => {
    const { coordinator, draft, save, notifySaveFailure } = setup();
    draft.setDocument({ a: 1 });
    save.mockRejectedValueOnce(new Error('Boom'));

    await coordinator.onUpdated(unique);

    expect(notifySaveFailure).toHaveBeenCalledTimes(1);
    expect(draft.isDirty()).toBe(true);
  });

  it('does not ask to save again when the workspace has been left', async () => {
    const { coordinator, draft, save, notifySaveFailure, canRetry } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });
    canRetry.mockReturnValue(false);

    await coordinator.onUpdated(unique);

    expect(notifySaveFailure).toHaveBeenCalledWith('docTypeRules_saveFailedAfterLeaving|docTypeRules_unnamedDocumentType');
  });

  it('does not ask to save again in a dialog, which is still closing when the save fails', async () => {
    const { coordinator, draft, save, notifySaveFailure, closesOnSave } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });
    closesOnSave.mockReturnValue(true);

    await coordinator.onUpdated(unique);

    expect(notifySaveFailure).toHaveBeenCalledWith('docTypeRules_saveFailedAfterLeaving|docTypeRules_unnamedDocumentType');
  });

  it.each([
    ['its name', { name: 'Page', alias: 'page' }, 'docTypeRules_namedDocumentType|Page'],
    ['its alias when it has no name', { name: ' ', alias: 'page' }, 'docTypeRules_namedDocumentType|page'],
    ['a general text when it has neither', { name: '', alias: '' }, 'docTypeRules_unnamedDocumentType'],
  ])('names the document type of a failed save with %s', async (_case, names, expected) => {
    const { coordinator, draft, save, notifySaveFailure } = setup({
      properties: [],
      containerUniques: [],
      isElement: false,
      ...names,
    });
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });

    await coordinator.onUpdated(unique);

    expect(notifySaveFailure.mock.calls).toEqual([[`docTypeRules_saveFailed|${expected}`]]);
  });

  it('still knows the name when the workspace was left during the save', async () => {
    const { coordinator, draft, save, notifySaveFailure, canRetry, getStructure } = setup({
      properties: [],
      containerUniques: [],
      isElement: false,
      name: 'Page',
    });
    const running = deferred();
    save.mockReturnValueOnce(running.promise);
    draft.setDocument({ a: 1 });

    const done = coordinator.onUpdated(unique);
    getStructure.mockReturnValue(undefined);
    canRetry.mockReturnValue(false);
    running.resolve({ kind: 'error', message: 'Broken' });
    await done;

    expect(notifySaveFailure.mock.calls).toEqual([
      ['docTypeRules_saveFailedAfterLeaving|docTypeRules_namedDocumentType|Page'],
    ]);
  });

  it('takes the message of a failed save away when the rules are saved after all, and replaces it on a next failure', async () => {
    const { coordinator, draft, save, notifySaveFailure, dismiss } = setup();
    draft.setDocument({ a: 1 });
    save
      .mockResolvedValueOnce({ kind: 'error', message: 'Broken' })
      .mockResolvedValueOnce({ kind: 'error', message: 'Broken' });

    await coordinator.onUpdated(unique);
    expect(dismiss).not.toHaveBeenCalled();
    await coordinator.onUpdated(unique);
    expect(dismiss).toHaveBeenCalledTimes(1);
    expect(notifySaveFailure).toHaveBeenCalledTimes(2);

    await coordinator.onUpdated(unique);
    expect(dismiss).toHaveBeenCalledTimes(2);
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
    const { coordinator, draft, save, notifySaveFailure } = setup();
    draft.setDocument({ a: 1 });
    save.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });

    void coordinator.onUpdated(unique);
    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledTimes(2);
    expect(notifySaveFailure).not.toHaveBeenCalled();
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

  it('keeps setting the old value back during a save as unsaved, and sends it with the next save', async () => {
    const { coordinator, draft, save } = setup();
    draft.load({ ...emptyRuleSet(), document: { a: 1 } });
    const running = deferred();
    save.mockReturnValueOnce(running.promise);
    draft.setDocument({ a: 2 });
    const done = coordinator.onUpdated(unique);

    draft.setDocument({ a: 1 });
    expect(coordinator.hasUnsavedChanges()).toBe(true);

    running.resolve(saved({ ...emptyRuleSet(), document: { a: 2 } }));
    await done;
    expect(coordinator.hasUnsavedChanges()).toBe(true);

    await coordinator.onUpdated(unique);
    expect(save.mock.calls.map(([, rules]) => rules.document)).toEqual([{ a: 2 }, { a: 1 }]);
    expect(coordinator.hasUnsavedChanges()).toBe(false);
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

  describe('after the trigger of a condition was deleted', () => {
    const dependent = { unique: 'p1', alias: 'dependent' };
    const conditional = { p1: { showWhen: [{ trigger: 'trigger', comparison: 'isEmpty' }] } };
    const withDeletedTrigger = () => {
      const all = setup({ properties: [dependent], containerUniques: [], isElement: false });
      all.draft.load({ ...emptyRuleSet(), properties: conditional });
      all.draft.noteAliases([dependent, { unique: 'trigger', alias: 'trigger' }]);
      return all;
    };

    it('sends nothing, as the server removed the condition itself, and a later edit goes without it', async () => {
      const { coordinator, draft, save } = withDeletedTrigger();

      await coordinator.onUpdated(unique);
      expect(save).not.toHaveBeenCalled();

      draft.setDocument({ a: 1 });
      await coordinator.onUpdated(unique);

      expect(save.mock.calls).toEqual([[unique, { ...emptyRuleSet(), document: { a: 1 } }]]);
      expect(draft.isDirty()).toBe(false);
    });

    it('sends an edit of the same save without the condition', async () => {
      const { coordinator, draft, save } = withDeletedTrigger();
      draft.setDocument({ a: 1 });

      await coordinator.onUpdated(unique);

      expect(save.mock.calls).toEqual([[unique, { ...emptyRuleSet(), document: { a: 1 } }]]);
    });
  });

  it('drops nothing when the structure is not known', async () => {
    const draftOnly = setup();
    const coordinator = new RulesSaveCoordinator({
      unique,
      draft: draftOnly.draft,
      save: draftOnly.save,
      load: draftOnly.load,
      notifyWarning: draftOnly.notifyWarning,
      notifyFailure: draftOnly.notifyFailure,
      notifySaveFailure: draftOnly.notifySaveFailure,
      getStructure: () => undefined,
      localize: (key) => key,
      canRetry: () => true,
      closesOnSave: () => false,
      refreshWarnings: () => {},
    });
    draftOnly.draft.setProperty('p1', 'title', { x: true });

    await coordinator.onUpdated(unique);

    expect(draftOnly.save).toHaveBeenCalledWith(unique, { ...emptyRuleSet(), properties: { p1: { x: true } } });
  });
});

describe('RulesSaveCoordinator warnings', () => {
  it('asks for the warnings after an update that saves no rules', async () => {
    const { coordinator, save, refreshWarnings } = setup();

    await coordinator.onUpdated(unique);

    expect(refreshWarnings.mock.calls).toEqual([[unique]]);
    expect(save).not.toHaveBeenCalled();
  });

  it('asks for no warnings when the rules are saved: the answer has them', async () => {
    const { coordinator, draft, save, refreshWarnings } = setup();
    draft.setDocument({ a: 1 });

    await coordinator.onUpdated(unique);

    expect(save).toHaveBeenCalledTimes(1);
    expect(refreshWarnings).not.toHaveBeenCalled();
  });

  it('asks for no warnings for another document type or a change elsewhere', async () => {
    const { coordinator, refreshWarnings } = setup();

    await coordinator.onUpdated('type-2');
    await coordinator.onChangedElsewhere(unique);

    expect(refreshWarnings).not.toHaveBeenCalled();
  });

  it('asks for no warnings when the workspace closes on save or has been left', async () => {
    const { coordinator, closesOnSave, canRetry, refreshWarnings } = setup();

    closesOnSave.mockReturnValue(true);
    await coordinator.onUpdated(unique);
    closesOnSave.mockReturnValue(false);
    canRetry.mockReturnValue(false);
    await coordinator.onUpdated(unique);

    expect(refreshWarnings).not.toHaveBeenCalled();
  });
});

describe('RulesSaveCoordinator.onChangedElsewhere', () => {
  const elsewhere: RuleSet = { ...emptyRuleSet(), document: { a: 'elsewhere' } };
  const changed: LoadResult = { kind: 'loaded', rules: elsewhere, warnings: [] };

  it('reloads the rules when nothing was edited, without a save or a re-key', async () => {
    const { coordinator, draft, load, save, getStructure, notifyWarning } = setup();
    load.mockResolvedValueOnce(changed);

    await coordinator.onChangedElsewhere(unique);

    expect(load).toHaveBeenCalledWith(unique);
    expect(draft.get()).toEqual(elsewhere);
    expect(draft.isDirty()).toBe(false);
    expect(save).not.toHaveBeenCalled();
    expect(getStructure).not.toHaveBeenCalled();
    expect(notifyWarning).not.toHaveBeenCalled();
  });

  it('keeps an edited draft and warns, without a save or a re-key', async () => {
    const { coordinator, draft, load, save, getStructure, notifyWarning } = setup();
    draft.setProperty('unsaved', 'title', { x: true });
    load.mockResolvedValueOnce(changed);

    await coordinator.onChangedElsewhere(unique);

    expect(draft.getProperty('unsaved')).toEqual({ x: true });
    expect(coordinator.hasUnsavedChanges()).toBe(true);
    expect(notifyWarning.mock.calls).toEqual([['docTypeRules_changedElsewhere']]);
    expect(save).not.toHaveBeenCalled();
    expect(getStructure).not.toHaveBeenCalled();
  });

  it('does not warn when the rules turn out to be the same', async () => {
    const { coordinator, draft, load, notifyWarning } = setup();
    draft.setDocument({ a: 1 });

    await coordinator.onChangedElsewhere(unique);

    expect(load).toHaveBeenCalledTimes(1);
    expect(notifyWarning).not.toHaveBeenCalled();
    expect(draft.isDirty()).toBe(true);
  });

  it('ignores another document type', async () => {
    const { coordinator, load } = setup();

    await coordinator.onChangedElsewhere('type-2');

    expect(load).not.toHaveBeenCalled();
  });

  it('waits for a running save before it reloads', async () => {
    const { coordinator, draft, load, save } = setup();
    const running = deferred();
    save.mockReturnValueOnce(running.promise);
    load.mockResolvedValueOnce(changed);
    draft.setDocument({ a: 1 });

    void coordinator.onUpdated(unique);
    const done = coordinator.onChangedElsewhere(unique);
    await Promise.resolve();
    expect(load).not.toHaveBeenCalled();

    running.resolve(saved({ ...emptyRuleSet(), document: { a: 1 } }));
    await done;
    expect(draft.get()).toEqual(elsewhere);
  });

  it('warns before a save that waited for the reload replaces the rules', async () => {
    const { coordinator, draft, load, save, notifyWarning } = setup();
    load.mockResolvedValueOnce(changed);
    draft.setDocument({ a: 1 });

    void coordinator.onChangedElsewhere(unique);
    await coordinator.onUpdated(unique);

    expect(notifyWarning).toHaveBeenCalledTimes(1);
    expect(save).toHaveBeenCalledTimes(1);
    expect(notifyWarning.mock.invocationCallOrder[0]).toBeLessThan(save.mock.invocationCallOrder[0]);
  });

  it('reports a failed reload and keeps the draft', async () => {
    const { coordinator, draft, load, notifyFailure } = setup();
    draft.setDocument({ a: 1 });
    load.mockResolvedValueOnce({ kind: 'error', message: 'Broken' });

    await coordinator.onChangedElsewhere(unique);

    expect(notifyFailure.mock.calls).toEqual([['docTypeRules_reloadFailed']]);
    expect(draft.getDocument()).toEqual({ a: 1 });
  });

  it('says nothing when the workspace has been left', async () => {
    const { coordinator, draft, load, canRetry, notifyWarning, notifyFailure } = setup();
    canRetry.mockReturnValue(false);
    draft.setDocument({ a: 1 });
    load.mockResolvedValueOnce(changed).mockResolvedValueOnce({ kind: 'notFound' });

    await coordinator.onChangedElsewhere(unique);
    await coordinator.onChangedElsewhere(unique);

    expect(load).toHaveBeenCalledTimes(2);
    expect(notifyWarning).not.toHaveBeenCalled();
    expect(notifyFailure).not.toHaveBeenCalled();
  });
});

describe('RulesSaveCoordinator.onUnrecognisedUpdate', () => {
  it('tells that edited rules were not saved, and keeps them', () => {
    const { coordinator, draft, save, load, notifySaveFailure } = setup();
    draft.setDocument({ a: 1 });

    expect(coordinator.onUnrecognisedUpdate(unique)).toBe(true);

    expect(notifySaveFailure.mock.calls).toEqual([['docTypeRules_saveNotRecognised|docTypeRules_unnamedDocumentType']]);
    expect(coordinator.hasUnsavedChanges()).toBe(true);
    expect(save).not.toHaveBeenCalled();
    expect(load).not.toHaveBeenCalled();
  });

  it('says nothing without edited rules or for another document type', () => {
    const { coordinator, draft, notifySaveFailure } = setup();

    expect(coordinator.onUnrecognisedUpdate(unique)).toBe(false);
    draft.setDocument({ a: 1 });
    expect(coordinator.onUnrecognisedUpdate('type-2')).toBe(false);

    expect(notifySaveFailure).not.toHaveBeenCalled();
  });
});
