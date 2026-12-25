import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbArrayState, UmbBooleanState, UmbStringState } from '@umbraco-cms/backoffice/observable-api';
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
  mocks.contexts.set('workspace', workspace).set('action', events).set('notification', { peek });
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

  return { workspace, peek, context, updated, updatedElsewhere };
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

  it('calls no API on save without rule changes', async () => {
    const { workspace, updated } = setup();
    workspace.open('t1');
    await settled();

    updated('t1');
    await settled();

    expect(mocks.save).not.toHaveBeenCalled();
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

  it('shows a failed save as a danger notification and retries on the next save', async () => {
    const { workspace, context, peek, updated } = setup();
    workspace.open('t1');
    await settled();
    context.setProperty('p1', 'title', { x: true });
    workspace.setOwner({ unique: 't1', properties: [{ unique: 'p1', alias: 'title' }] });
    mocks.save.mockResolvedValueOnce({ error: { status: 500 } });

    updated('t1');
    await settled();
    expect(peek.mock.calls).toEqual([['danger', { data: { message: 'docTypeRules_saveFailed' } }]]);
    expect(context.getProperty('p1')).toEqual({ x: true });

    updated('t1');
    await settled();
    expect(mocks.save).toHaveBeenCalledTimes(2);
    expect(peek).toHaveBeenCalledTimes(1);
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
    const { workspace, context, peek, updated } = setup();
    workspace.open('t1');
    await settled();
    context.setDocument({ a: 2 });
    mocks.save.mockResolvedValue({ error: { status: 500 } });

    updated('t1');
    context.destroy();
    await settled();

    expect(peek.mock.calls).toEqual([['danger', { data: { message: 'docTypeRules_saveFailedAfterLeaving' } }]]);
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

  describe('when the own save cannot be recognised', () => {
    it('stores nothing, tells the editor, keeps the draft and logs once', async () => {
      const { workspace, context, peek, updated } = setup();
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
      expect(peek.mock.calls[0]).toEqual(['danger', { data: { message: 'docTypeRules_saveNotRecognised' } }]);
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
