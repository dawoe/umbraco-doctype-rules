import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbArrayState, UmbBooleanState, UmbObjectState, UmbStringState } from '@umbraco-cms/backoffice/observable-api';
import { manifests } from '../manifests.js';
import { DocTypeRulesWorkspaceContext } from './rules-workspace.context.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from './rules-workspace.context-token.js';
import { emptyRuleSet, type RuleSet } from './types.js';

// Checks the wiring to Umbraco against small stand-ins: Umbraco's own classes need a browser. The sequences below
// follow UmbContentTypeWorkspaceContextBase.

const mocks = vi.hoisted(() => ({
  contexts: new Map<unknown, unknown>(),
  load: vi.fn(),
  save: vi.fn(),
  openModal: vi.fn(),
}));

// The manifests hold these classes themselves, and their Umbraco modules do not load here.
vi.mock('../effective/block-rules.context.js', () => ({ DocTypeRulesBlockRulesContext: class {} }));
vi.mock('../effective/effective-rules.context.js', () => ({ DocTypeRulesEffectiveRulesContext: class {} }));
vi.mock('../groups/group-rules.context.js', () => ({ GroupRulesDocumentContext: class {}, GroupRulesBlockContext: class {} }));
vi.mock('../show-when/show-when.context.js', () => ({ DocTypeRulesShowWhenBlockContext: class {}, DocTypeRulesShowWhenDocumentContext: class {} }));
vi.mock('../mandatory-when/mandatory-when.context.js', () => ({ DocTypeRulesMandatoryWhenBlockContext: class {}, DocTypeRulesMandatoryWhenDocumentContext: class {} }));
vi.mock('@umbraco-cms/backoffice/class-api', () => ({
  // Like Umbraco's, it hands out `undefined` once more when it is destroyed or has nothing to observe.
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
vi.mock('@umbraco-cms/backoffice/localization-api', () => ({
  UmbLocalizationController: class {
    term = (key: string, ...args: string[]) => [key, ...args].join('|');
    string = (text: string | undefined) => text?.replace('#page', 'Translated page') ?? '';
  },
}));
vi.mock('@umbraco-cms/backoffice/action', () => ({ UMB_ACTION_EVENT_CONTEXT: 'action' }));
vi.mock('@umbraco-cms/backoffice/notification', () => ({ UMB_NOTIFICATION_CONTEXT: 'notification' }));
vi.mock('@umbraco-cms/backoffice/entity-action', () => ({ UmbEntityUpdatedEvent: { TYPE: 'entity-updated' } }));
vi.mock('@umbraco-cms/backoffice/modal', () => ({ UMB_DISCARD_CHANGES_MODAL: 'discard', umbOpenModal: mocks.openModal }));
vi.mock('@umbraco-cms/backoffice/document-type', () => ({
  UMB_DOCUMENT_TYPE_ENTITY_TYPE: 'document-type',
  UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT: 'workspace',
  UMB_EDIT_DOCUMENT_TYPE_WORKSPACE_PATH_PATTERN: { generateLocal: ({ unique }: { unique: string }) => `edit/${unique}` },
}));
vi.mock('./rules.requests.js', () => ({ createLoadRules: () => mocks.load, createSaveRules: () => mocks.save }));

type Owner = {
  unique: string;
  isElement: boolean;
  name?: string;
  alias?: string;
  properties: Array<{ unique: string; alias: string }>;
  containers: Array<{ id: string }>;
};

const stored: RuleSet = { ...emptyRuleSet(), document: { a: 1 } };
const warning = { code: 'w', message: 'Look', propertyKey: null };

class FakeWorkspace {
  #unique = new UmbStringState<string | null>(null);
  #isNew = new UmbBooleanState(undefined);
  #owners = new UmbArrayState<Owner, string>([], (x) => x.unique);
  unique = this.#unique.asObservable();
  isNew = this.#isNew.asObservable();
  isElement = this.#owners.asObservablePart((x) => x[0]?.isElement);
  structure = {
    ownerContentType: this.#owners.asObservablePart((x) => x[0]),
    getOwnerContentType: () => this.#owners.getValue()[0],
  };
  path = '';
  _workspaceEventUnique = crypto.randomUUID();
  modalContext?: object;
  routes = { getActiveLocalPath: () => this.path };
  getUnique = () => this.#unique.getValue();
  getHasUnpersistedChanges = vi.fn(() => false);

  /** Umbraco's `load` sets the unique first; the previous document type stays until the next one has arrived. */
  switchTo(unique: string) {
    this.#isNew.setValue(undefined);
    this.#unique.setValue(unique);
  }

  setOwner(owner: Partial<Owner> & { unique: string }) {
    this.#owners.setValue([{ isElement: false, properties: [], containers: [], ...owner }]);
  }
  open(unique: string) {
    this.#isNew.setValue(undefined);
    this.#unique.setValue(unique);
    this.path = `edit/${unique}`;
    this.setOwner({ unique });
    this.#isNew.setValue(false);
  }
  scaffold(unique: string) {
    this.#isNew.setValue(undefined);
    this.path = 'create/parent/document-type-root/null/null';
    this.setOwner({ unique });
    this.#unique.setValue(unique);
    this.#isNew.setValue(true);
  }
  created() {
    this.#isNew.setValue(false);
  }
}

const settled = () => new Promise((resolve) => setTimeout(resolve));

const latest = <T>(source: { subscribe(callback: (value: T) => void): unknown }) => {
  let value!: T;
  source.subscribe((v) => (value = v));
  return value;
};

const setup = () => {
  const workspace = new FakeWorkspace();
  const events = new EventTarget();
  const peek = vi.fn();
  const close = vi.fn();
  const stay = vi.fn((_color: string, _options: unknown) => ({ close }));
  mocks.contexts.set('workspace', workspace).set('action', events).set('notification', { peek, stay });
  const context = new DocTypeRulesWorkspaceContext({} as never);
  const updated = (unique: string, entityType = 'document-type', eventUnique: string | undefined = workspace._workspaceEventUnique) =>
    events.dispatchEvent(
      Object.assign(new Event('entity-updated'), {
        getUnique: () => unique,
        getEntityType: () => entityType,
        getEventUnique: () => eventUnique,
      }),
    );
  const updatedElsewhere = (unique: string) => updated(unique, 'document-type', 'another workspace');

  return { workspace, peek, stay, close, context, updated, updatedElsewhere };
};

const navigate = (url: string) => {
  const event = new CustomEvent('willchangestate', { cancelable: true, detail: { url } });
  window.dispatchEvent(event);
  return event.defaultPrevented;
};

describe('DocTypeRulesWorkspaceContext', () => {
  beforeEach(() => {
    vi.stubGlobal('window', new EventTarget());
    mocks.load.mockReset().mockResolvedValue({ data: { rules: stored, warnings: [warning] } });
    mocks.save.mockReset().mockImplementation(async (_unique: string, { rules }: { rules: RuleSet }) => ({ data: { rules, warnings: [] } }));
    mocks.openModal.mockReset().mockReturnValue(new Promise(() => {}));
  });

  it('is registered on the document type workspace', () => {
    expect(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT.toString()).toContain('DocTypeRules.WorkspaceContext');
    expect(manifests).toContainEqual(
      expect.objectContaining({
        type: 'workspaceContext',
        alias: 'DocTypeRules.WorkspaceContext.DocumentType',
        conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.DocumentType' }],
      }),
    );
  });

  it('loads the rules of an existing document type', async () => {
    const { workspace, context } = setup();

    workspace.open('t1');
    expect(latest(context.ready)).toBe(false);
    await settled();

    expect(mocks.load.mock.calls).toEqual([['t1']]);
    expect(latest(context.ready)).toBe(true);
    expect(latest(context.document)).toEqual({ a: 1 });
    expect(latest(context.warnings)).toEqual([warning]);
    expect(latest(context.isElement)).toBe(false);
  });

  it('saves the draft after Umbraco updated the document type, and not for other entities', async () => {
    const { workspace, context, updated } = setup();
    workspace.open('t1');
    await settled();
    context.setDocument({ a: 2 });

    updated('t1', 'media-type');
    updated('t2');
    expect(mocks.save).not.toHaveBeenCalled();

    updated('t1');
    await settled();
    expect(mocks.save.mock.calls).toEqual([['t1', { rules: { ...stored, document: { a: 2 } } }]]);
  });

  it('keeps a condition on a property of the document type that was open before, which can be a composition', async () => {
    const { workspace, context, updated } = setup();
    const showWhen = [{ trigger: 'of-composition', comparison: 'isEmpty' }];
    const trigger = { unique: 'of-composition', alias: 'title' };
    const dependent = { unique: 'p1', alias: 'dependent' };
    mocks.load.mockResolvedValue({ data: { rules: { ...emptyRuleSet(), properties: { p1: { showWhen } } }, warnings: [] } });
    workspace.open('composition');
    workspace.switchTo('t1');
    workspace.setOwner({ unique: 'composition', properties: [trigger] });
    workspace.setOwner({ unique: 't1', properties: [dependent] });
    workspace.created();
    await settled();

    updated('t1');
    await settled();

    expect(context.getProperty('p1')).toEqual({ showWhen });
  });

  describe('on a save without rule changes', () => {
    const fresh = { ...warning, message: 'Fresh' };
    const answer = (...warnings: object[]) => ({ data: { rules: { ...emptyRuleSet(), document: { a: 'server' } }, warnings } });
    /** The next load answers when the test says so. */
    const deferred = () => {
      let resolve!: (value: unknown) => void;
      mocks.load.mockReturnValueOnce(new Promise((r) => (resolve = r)));
      return (value: unknown) => {
        resolve(value);
        return settled();
      };
    };
    const opened = async () => {
      const all = setup();
      all.workspace.open('t1');
      await settled();
      mocks.load.mockClear().mockResolvedValue(answer(fresh));
      return all;
    };

    it('takes only the warnings of one GET, and saves nothing', async () => {
      const { context, updated } = await opened();

      updated('t1');
      await settled();

      expect(mocks.load.mock.calls).toEqual([['t1']]);
      expect(mocks.save).not.toHaveBeenCalled();
      expect(latest(context.warnings)).toEqual([fresh]);
      expect(context.getDocument()).toEqual({ a: 1 });
    });

    it('leaves a change alone that was made while the GET was running', async () => {
      const { context, peek, updated } = await opened();
      const respond = deferred();

      updated('t1');
      context.setDocument({ a: 2 });
      await respond(answer(fresh));

      expect(latest(context.warnings)).toEqual([fresh]);
      expect(context.getDocument()).toEqual({ a: 2 });
      expect(peek).not.toHaveBeenCalled();
      expect(navigate('/umbraco/section/content')).toBe(true);
    });

    it('requests nothing in a dialog, which closes on save', async () => {
      const { workspace, updated } = await opened();
      workspace.modalContext = {};

      updated('t1');
      await settled();

      expect(mocks.load).not.toHaveBeenCalled();
    });

    it('keeps the old warnings and logs once when the GET fails', async () => {
      const { context, peek, stay, updated } = await opened();
      const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
      mocks.load.mockResolvedValue({ error: { status: 500 } });

      updated('t1');
      await settled();

      expect(latest(context.warnings)).toEqual([warning]);
      expect(warn).toHaveBeenCalledTimes(1);
      expect(peek).not.toHaveBeenCalled();
      expect(stay).not.toHaveBeenCalled();
      warn.mockRestore();
    });

    it('drops an answer, also a failed one, that arrives after another document type was opened', async () => {
      const { workspace, context, updated } = await opened();
      const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
      const respondFirst = deferred();
      updated('t1');
      await settled();
      const respondSecond = deferred();
      updated('t1');
      await settled();
      const respondNext = deferred();
      workspace.open('t2');

      await respondSecond({ error: { status: 500 } });
      await respondFirst(answer(fresh));
      expect(latest(context.warnings)).toEqual([]);
      await respondNext(answer(warning));

      expect(latest(context.warnings)).toEqual([warning]);
      expect(warn).not.toHaveBeenCalled();
      warn.mockRestore();
    });

    it('sets no warnings after it was destroyed', async () => {
      const { context, updated } = await opened();
      const respond = deferred();
      updated('t1');
      await settled();
      context.destroy();
      const setValue = vi.spyOn(UmbObjectState.prototype, 'setValue');

      await respond(answer(fresh));

      expect(setValue).not.toHaveBeenCalled();
      setValue.mockRestore();
    });

    it('drops an answer that arrives after a later save of the rules gave its warnings', async () => {
      const { context, updated } = await opened();
      const respond = deferred();
      updated('t1');
      await settled();
      context.setDocument({ a: 2 });
      updated('t1');
      await settled();
      expect(mocks.save).toHaveBeenCalledTimes(1);

      await respond(answer(fresh));

      expect(latest(context.warnings)).toEqual([]);
    });

    it('takes the answer of the last save when an earlier one arrives after it', async () => {
      const { context, updated } = await opened();
      const respondFirst = deferred();
      updated('t1');
      await settled();
      updated('t1');
      await settled();

      await respondFirst(answer(warning));

      expect(latest(context.warnings)).toEqual([fresh]);
    });

    it('requests the warnings after a load that was still running', async () => {
      const { workspace, context, updated } = setup();
      const respond = deferred();
      workspace.open('t1');
      mocks.load.mockResolvedValue(answer(fresh));
      updated('t1');
      await settled();
      expect(mocks.load).toHaveBeenCalledTimes(1);

      await respond({ data: { rules: stored, warnings: [warning] } });

      expect(mocks.load).toHaveBeenCalledTimes(2);
      expect(latest(context.warnings)).toEqual([fresh]);
      expect(context.getDocument()).toEqual({ a: 1 });
    });

    it('requests nothing when the rules could not be loaded', async () => {
      const { workspace, updated } = setup();
      mocks.load.mockResolvedValue({ error: { status: 500 } });
      workspace.open('t1');
      await settled();

      updated('t1');
      await settled();

      expect(mocks.load).toHaveBeenCalledTimes(1);
    });
  });

  it('saves the draft once a new document type is created, without loading', async () => {
    const { workspace, context } = setup();
    workspace.scaffold('n1');
    expect(latest(context.ready)).toBe(true);
    context.setDocument({ a: 5 });
    expect(mocks.save).not.toHaveBeenCalled();

    workspace.created();
    await settled();

    expect(mocks.load).not.toHaveBeenCalled();
    expect(mocks.save.mock.calls).toEqual([['n1', { rules: { ...emptyRuleSet(), document: { a: 5 } } }]]);
  });

  it('starts over for another document type and does not take opening it for a create', async () => {
    const { workspace, context } = setup();
    workspace.scaffold('n1');
    context.setDocument({ a: 5 });

    workspace.open('t1');
    await settled();

    expect(mocks.save).not.toHaveBeenCalled();
    expect(context.getDocument()).toEqual({ a: 1 });
  });

  it('ignores an answer that arrives after another document type was opened', async () => {
    const { workspace, context } = setup();
    let answerFirst!: (answer: unknown) => void;
    mocks.load.mockReturnValueOnce(new Promise((resolve) => (answerFirst = resolve)));
    workspace.open('t1');
    workspace.open('t2');
    await settled();

    answerFirst({ data: { rules: { ...emptyRuleSet(), document: { first: true } }, warnings: [] } });
    await settled();

    expect(context.getDocument()).toEqual({ a: 1 });
    expect(latest(context.document)).toEqual({ a: 1 });
    expect(latest(context.warnings)).toEqual([warning]);
  });

  it('accepts no changes when loading failed, so a save cannot replace the stored rules', async () => {
    const { workspace, context, peek, updated } = setup();
    mocks.load.mockResolvedValue({ error: { status: 500 } });
    vi.spyOn(console, 'warn').mockImplementationOnce(() => {});
    workspace.open('t1');
    await settled();

    expect(peek).toHaveBeenCalledWith('danger', { data: { message: 'docTypeRules_loadFailed' } });
    expect(latest(context.ready)).toBe(false);

    context.setDocument({ a: 2 });
    updated('t1');
    await settled();
    expect(mocks.save).not.toHaveBeenCalled();
  });

  it('shows a failed save as a danger notification that stays until the next save succeeds', async () => {
    const { workspace, context, peek, stay, close, updated } = setup();
    workspace.open('t1');
    await settled();
    context.setProperty('p1', 'title', { x: true });
    workspace.setOwner({ unique: 't1', name: '#page', properties: [{ unique: 'p1', alias: 'title' }] });
    mocks.save.mockResolvedValueOnce({ error: { status: 500 } });

    updated('t1');
    await settled();
    expect(stay.mock.calls).toEqual([
      ['danger', { data: { message: 'docTypeRules_saveFailed|docTypeRules_namedDocumentType|Translated page' } }],
    ]);
    expect(close).not.toHaveBeenCalled();
    expect(context.getProperty('p1')).toEqual({ x: true });

    updated('t1');
    await settled();
    expect(mocks.save).toHaveBeenCalledTimes(2);
    expect(stay).toHaveBeenCalledTimes(1);
    expect(close).toHaveBeenCalledTimes(1);
    expect(peek).not.toHaveBeenCalled();
  });

  it('asks before leaving with only rule changes, but not for its own create to edit redirect', async () => {
    const { workspace, context } = setup();
    workspace.scaffold('n1');
    context.setDocument({ a: 5 });
    mocks.save.mockResolvedValue({ error: { status: 500 } });
    workspace.created();
    await settled();

    expect(navigate('/umbraco/section/settings/workspace/document-type/edit/n1')).toBe(false);
    expect(navigate('/umbraco/section/content')).toBe(true);
    expect(mocks.openModal).toHaveBeenCalledTimes(1);
  });

  it('does not ask when Umbraco has changes itself', async () => {
    const { workspace, context } = setup();
    workspace.open('t1');
    await settled();
    context.setDocument({ a: 2 });
    workspace.getHasUnpersistedChanges.mockReturnValue(true);

    expect(navigate('/umbraco/section/content')).toBe(false);
  });

  it('stops saving and guarding after destroy', async () => {
    const { workspace, context, updated } = setup();
    workspace.open('t1');
    await settled();
    context.setDocument({ a: 2 });

    context.destroy();
    updated('t1');

    expect(navigate('/umbraco/section/content')).toBe(false);
    expect(mocks.save).not.toHaveBeenCalled();
  });

  it('sets no state after destroying it, which Umbraco 17.4 does not allow', () => {
    const { workspace, context } = setup();
    workspace.open('t1');
    const setValue = UmbBooleanState.prototype.setValue;
    const spy = vi.spyOn(UmbBooleanState.prototype, 'setValue').mockImplementation(function (this: UmbBooleanState<boolean>, value) {
      if (!(this as unknown as { _subject?: unknown })._subject) {
        throw new Error('_subject is undefined');
      }
      setValue.call(this, value);
    });

    expect(() => context.destroy()).not.toThrow();
    spy.mockRestore();
  });

  it('reports a save that fails after the workspace was left', async () => {
    const { workspace, context, stay, updated } = setup();
    workspace.open('t1');
    workspace.setOwner({ unique: 't1', name: 'Page' });
    await settled();
    context.setDocument({ a: 2 });
    mocks.save.mockResolvedValue({ error: { status: 500 } });

    updated('t1');
    context.destroy();
    await settled();

    expect(stay.mock.calls).toEqual([
      ['danger', { data: { message: 'docTypeRules_saveFailedAfterLeaving|docTypeRules_namedDocumentType|Page' } }],
    ]);
  });

  describe('when the document type is saved in another workspace', () => {
    const elsewhere = { data: { rules: { ...emptyRuleSet(), document: { a: 'elsewhere' } }, warnings: [] } };

    it('reloads an unedited draft and does not save', async () => {
      const { workspace, context, peek, updatedElsewhere } = setup();
      workspace.open('t1');
      await settled();
      mocks.load.mockResolvedValue(elsewhere);

      updatedElsewhere('t1');
      await settled();

      expect(latest(context.document)).toEqual({ a: 'elsewhere' });
      expect(latest(context.warnings)).toEqual([]);
      expect(mocks.save).not.toHaveBeenCalled();
      expect(peek).not.toHaveBeenCalled();
      // The reload brings the warnings: there is no extra request for them.
      expect(mocks.load).toHaveBeenCalledTimes(2);
    });

    it('keeps an edited draft, warns, and neither saves nor re-keys', async () => {
      const { workspace, context, peek, updated, updatedElsewhere } = setup();
      workspace.open('t1');
      await settled();
      context.setProperty('p1', 'title', { x: true });
      mocks.load.mockResolvedValue(elsewhere);

      updatedElsewhere('t1');
      await settled();

      expect(mocks.save).not.toHaveBeenCalled();
      expect(context.getProperty('p1')).toEqual({ x: true });
      expect(peek.mock.calls).toEqual([['warning', { data: { message: 'docTypeRules_changedElsewhere' } }]]);

      workspace.setOwner({ unique: 't1', properties: [{ unique: 'p1', alias: 'title' }] });
      updated('t1');
      await settled();
      expect(mocks.save).toHaveBeenCalledTimes(1);
    });

    it('reloads again once the other workspace has stored its rules, even when it closed meanwhile', async () => {
      const outer = setup();
      outer.workspace.open('t1');
      await settled();
      const inner = new FakeWorkspace();
      mocks.contexts.set('workspace', inner);
      const innerContext = new DocTypeRulesWorkspaceContext({} as never);
      inner.open('t1');
      await settled();
      innerContext.setDocument({ a: 'elsewhere' });
      let answer!: (value: unknown) => void;
      mocks.save.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));

      // The event of the inner workspace arrives while its rules are still on their way to the server.
      outer.updated('t1', 'document-type', inner._workspaceEventUnique);
      innerContext.destroy();
      await settled();
      expect(outer.context.getDocument()).toEqual({ a: 1 });

      mocks.load.mockResolvedValue(elsewhere);
      answer(elsewhere);
      await settled();

      expect(outer.context.getDocument()).toEqual({ a: 'elsewhere' });
      expect(mocks.save).toHaveBeenCalledTimes(1);
    });

    it('does not reload after its own save', async () => {
      const { workspace, context, updated } = setup();
      workspace.open('t1');
      await settled();
      context.setDocument({ a: 2 });

      updated('t1');
      await settled();

      expect(mocks.save).toHaveBeenCalledTimes(1);
      expect(mocks.load).toHaveBeenCalledTimes(1);
    });

    it('reloads after a load that was still running', async () => {
      const { workspace, context, updatedElsewhere } = setup();
      let answer!: (value: unknown) => void;
      mocks.load.mockReturnValueOnce(new Promise((resolve) => (answer = resolve))).mockResolvedValue(elsewhere);
      workspace.open('t1');

      updatedElsewhere('t1');
      answer({ data: { rules: stored, warnings: [] } });
      await settled();

      expect(context.getDocument()).toEqual({ a: 'elsewhere' });
    });
  });

  it('reports a failed save in a dialog as one that cannot be repeated', async () => {
    const { workspace, context, stay, updated } = setup();
    workspace.modalContext = {};
    workspace.open('t1');
    await settled();
    context.setDocument({ a: 2 });
    mocks.save.mockResolvedValue({ error: { status: 500 } });

    updated('t1');
    await settled();

    expect(stay.mock.calls).toEqual([
      ['danger', { data: { message: 'docTypeRules_saveFailedAfterLeaving|docTypeRules_unnamedDocumentType' } }],
    ]);
  });

  describe('when the own save cannot be recognised', () => {
    it('stores nothing, tells the editor, keeps the draft and logs once', async () => {
      const { workspace, context, stay, close, updated } = setup();
      const error = vi.spyOn(console, 'error').mockImplementation(() => {});
      (workspace as { _workspaceEventUnique?: string })._workspaceEventUnique = undefined;
      workspace.open('t1');
      await settled();
      context.setDocument({ a: 2 });

      updated('t1');
      await settled();
      updated('t1');
      await settled();

      expect(mocks.save).not.toHaveBeenCalled();
      expect(stay.mock.calls[0]).toEqual([
        'danger',
        { data: { message: 'docTypeRules_saveNotRecognised|docTypeRules_unnamedDocumentType' } },
      ]);
      // The second save replaces the message instead of adding one.
      expect(stay).toHaveBeenCalledTimes(2);
      expect(close).toHaveBeenCalledTimes(1);
      expect(context.getDocument()).toEqual({ a: 2 });
      expect(navigate('/umbraco/section/content')).toBe(true);
      expect(error).toHaveBeenCalledTimes(1);
      error.mockRestore();
    });

    it('still takes over rules saved elsewhere while nothing was edited', async () => {
      const { workspace, context, peek, updated } = setup();
      const error = vi.spyOn(console, 'error').mockImplementation(() => {});
      (workspace as { _workspaceEventUnique?: string })._workspaceEventUnique = undefined;
      workspace.open('t1');
      await settled();
      mocks.load.mockResolvedValue({ data: { rules: { ...emptyRuleSet(), document: { a: 'elsewhere' } }, warnings: [] } });

      updated('t1');
      await settled();

      expect(context.getDocument()).toEqual({ a: 'elsewhere' });
      expect(peek).not.toHaveBeenCalled();
      error.mockRestore();
    });
  });

  it('tells that loading failed, until another document type is opened', async () => {
    mocks.load.mockRejectedValue(new Error('down'));
    const { workspace, context } = setup();

    workspace.open('a');
    expect(latest(context.loadFailed)).toBe(false);
    await settled();
    expect(latest(context.loadFailed)).toBe(true);
    expect(latest(context.ready)).toBe(false);

    mocks.load.mockReset().mockResolvedValue({ data: { rules: stored, warnings: [] } });
    workspace.open('b');
    expect(latest(context.loadFailed)).toBe(false);
  });

  it('discards the held rules of a property', async () => {
    const { workspace, context } = setup();
    workspace.open('a');
    await settled();

    const hold = context.holdProperty('p');
    context.setProperty('p', 'title', { x: true });
    hold.discard();

    expect(context.getProperty('p')).toEqual({});
  });

  it('tells that the draft changed on every edit, discard and reload, and not without one', async () => {
    const { workspace, context, updatedElsewhere } = setup();
    workspace.open('a');
    await settled();
    const seen: unknown[] = [];
    let count = 0;
    context.changed.subscribe((value) => {
      count = value;
      seen.push(context.getProperty('p'));
    });
    const grows = async (change: () => unknown) => {
      const before = count;
      change();
      await settled();
      return count > before;
    };
    // Only what an observable gives to a new subscriber.
    expect(seen).toEqual([{}]);

    const hold = context.holdProperty('p');
    expect(seen).toHaveLength(1);
    context.setProperty('p', 'title', { x: true });
    expect(seen).toEqual([{}, { x: true }]);
    hold.discard();
    expect(seen).toEqual([{}, { x: true }, {}]);

    expect(await grows(() => context.setDocument({ a: 2 }))).toBe(true);
    expect(await grows(() => context.setDocument({ a: 1 }))).toBe(true);
    expect(await grows(() => context.setContainer('c', { y: 1 }))).toBe(true);
    expect(await grows(() => context.setContainer('c', { y: undefined }))).toBe(true);
    mocks.load.mockResolvedValue({ data: { rules: { ...emptyRuleSet(), document: { a: 'elsewhere' } }, warnings: [] } });
    expect(await grows(() => updatedElsewhere('a'))).toBe(true);
    expect(context.getDocument()).toEqual({ a: 'elsewhere' });
    expect(await grows(() => context.getProperty('p'))).toBe(false);
  });

  it('does not know whether it is an element type while another document type is still in the workspace', async () => {
    const { workspace, context } = setup();
    workspace.open('a');
    await settled();
    expect(latest(context.isElement)).toBe(false);

    workspace.switchTo('b');
    await settled();
    expect(latest(context.isElement)).toBeUndefined();

    workspace.setOwner({ unique: 'b', isElement: true });
    expect(latest(context.isElement)).toBe(true);
  });

});
