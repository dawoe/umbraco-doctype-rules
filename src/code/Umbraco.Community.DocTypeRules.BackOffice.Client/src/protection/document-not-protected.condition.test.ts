import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  UmbRequestReloadChildrenOfEntityEvent,
  UmbRequestReloadStructureForEntityEvent,
} from '@umbraco-cms/backoffice/entity-action';
import { UmbStringState } from '@umbraco-cms/backoffice/observable-api';
import { EffectiveRulesLoader } from '../effective/effective-rules-loader.js';
import { RulesSavedEvent } from '../rules/rules-saved.event.js';
import type { EffectiveRules } from '../rules/types.js';
import type { ProtectedAction } from './action-permitted.js';
import { DocumentNotProtectedCondition } from './document-not-protected.condition.js';
import { UMB_DOCTYPE_PROTECTION_RULES_CONTEXT } from './protection-rules.context-token.js';

const mocks = vi.hoisted(() => ({
  contexts: new Map<unknown, unknown>(),
  requestItems: vi.fn(),
  getItemDocument: vi.fn(),
}));

vi.mock('@umbraco-cms/backoffice/extension-registry', async () =>
  (await import('../rules/conditions/condition-base.stub.js')).stub(mocks.contexts),
);
vi.mock('@umbraco-cms/backoffice/context-api', () => ({ UmbContextToken: class {} }));
vi.mock('@umbraco-cms/backoffice/action', () => ({ UMB_ACTION_EVENT_CONTEXT: 'action' }));
vi.mock('@umbraco-cms/backoffice/external/backend-api', () => ({
  DocumentService: { getItemDocument: mocks.getItemDocument },
}));
vi.mock('@umbraco-cms/backoffice/resources', () => ({ tryExecute: (_host: unknown, request: unknown) => request }));
vi.mock('@umbraco-cms/backoffice/entity-action', () => {
  const reloadEvent = (type: string) =>
    class extends Event {
      static readonly TYPE = type;
      #args: { unique: string | null; entityType: string };
      constructor(args: { unique: string | null; entityType: string }) {
        super(type);
        this.#args = args;
      }
      getUnique = () => this.#args.unique;
      getEntityType = () => this.#args.entityType;
    };

  return {
    UmbRequestReloadStructureForEntityEvent: reloadEvent('request-reload-structure-for-entity'),
    UmbRequestReloadChildrenOfEntityEvent: reloadEvent('request-reload-children-of-entity'),
  };
});
vi.mock('@umbraco-cms/backoffice/entity', () => ({ UMB_ENTITY_CONTEXT: 'entity' }));
vi.mock('@umbraco-cms/backoffice/document', () => ({
  UMB_DOCUMENT_ENTITY_TYPE: 'document',
  UMB_DOCUMENT_ROOT_ENTITY_TYPE: 'document-root',
  UmbDocumentItemRepository: class {
    requestItems = mocks.requestItems;
  },
}));

type Item = { unique: string; documentType: { unique: string }; variants: Array<{ state: string }> };

/** An item as Umbraco's repository has it. Its state is what was cached: publishing does not refresh it. */
const answer = (unique: string, type: string) => ({
  data: [{ unique, documentType: { unique: type }, variants: [{ state: 'Draft' }] } satisfies Item],
});

/** What the server says about the page now. */
const serverState = (state: string) => mocks.getItemDocument.mockResolvedValue({ data: [{ variants: [{ state }] }] });

const settled = () => new Promise((resolve) => setTimeout(resolve));

/** Which rules each document type has; a type that is not here cannot be loaded. */
let types: Record<string, Record<string, boolean>>;

const open = (unique: string | null = 'page', entityType = 'document') => {
  const current = new UmbStringState<string | null>(unique);
  mocks.contexts.set('entity', {
    entityType: new UmbStringState(entityType).asObservable(),
    unique: current.asObservable(),
  });
  return current;
};

const condition = (rule: ProtectedAction) =>
  new DocumentNotProtectedCondition({} as never, { config: { rule } } as never);

describe('DocumentNotProtectedCondition', () => {
  let events: EventTarget;

  beforeEach(() => {
    mocks.contexts.clear();
    events = new EventTarget();
    mocks.contexts.set('action', events);
    mocks.getItemDocument.mockReset();
    mocks.requestItems.mockReset();
    types = { free: {}, keep: { preventUnpublish: true }, stay: { preventDelete: true } };
    mocks.contexts.set(UMB_DOCTYPE_PROTECTION_RULES_CONTEXT, {
      forContentType: async (unique: string) => types[unique] && { document: types[unique] },
    });
  });

  const permittedFor = async (rule: ProtectedAction, type: string, state = 'Draft') => {
    open();
    mocks.requestItems.mockResolvedValue(answer('page', type));
    serverState(state);
    const subject = condition(rule);
    await settled();
    return subject.permitted;
  };

  it('is_permitted_before_anything_is_known', () => {
    open();
    mocks.requestItems.mockReturnValue(new Promise(() => {}));

    expect(condition('unpublish').permitted).toBe(true);
    expect(mocks.requestItems).toHaveBeenCalledWith(['page']);
  });

  it('is permitted without an entity', () => {
    expect(condition('unpublish').permitted).toBe(true);
    expect(mocks.requestItems).not.toHaveBeenCalled();
  });

  it('is permitted for an entity that is not a document, without asking', () => {
    open('page', 'media');

    expect(condition('trash').permitted).toBe(true);
    expect(mocks.requestItems).not.toHaveBeenCalled();
  });

  it('is permitted on a type without rules', async () => {
    expect(await permittedFor('trash', 'free', 'Published')).toBe(true);
  });

  it('is_not_permitted_for_unpublish_on_a_type_with_prevent_unpublish', async () => {
    expect(await permittedFor('unpublish', 'keep')).toBe(false);
  });

  it('trash_is_not_permitted_on_a_published_page_with_prevent_unpublish', async () => {
    expect(await permittedFor('trash', 'keep', 'PublishedPendingChanges')).toBe(false);
  });

  it('trash_is_permitted_on_an_unpublished_page_with_prevent_unpublish', async () => {
    expect(await permittedFor('trash', 'keep')).toBe(true);
  });

  it('is not permitted for delete on a type with prevent delete', async () => {
    expect(await permittedFor('delete', 'stay')).toBe(false);
  });

  it('does not ask the server for the state when the answer does not depend on it', async () => {
    types.both = { preventUnpublish: true, preventDelete: true };
    await permittedFor('trash', 'free', 'Published');
    await permittedFor('trash', 'stay', 'Published');
    await permittedFor('trash', 'both', 'Published');
    await permittedFor('unpublish', 'keep', 'Published');
    await permittedFor('delete', 'keep', 'Published');

    expect(mocks.getItemDocument).not.toHaveBeenCalled();
  });

  it('takes the published state from the server, not from the cached item', async () => {
    expect(await permittedFor('trash', 'keep', 'Published')).toBe(false);
    expect(mocks.getItemDocument).toHaveBeenCalledWith({ query: { id: ['page'] } });
  });

  it('is permitted when the state cannot be loaded', async () => {
    open();
    mocks.requestItems.mockResolvedValue(answer('page', 'keep'));
    mocks.getItemDocument.mockResolvedValue({ error: new Error('down') });
    const subject = condition('trash');
    await settled();

    expect(subject.permitted).toBe(true);
  });

  it('ignores a state that arrives late for a previous page', async () => {
    const current = open('first');
    let late!: (response: unknown) => void;
    mocks.requestItems.mockImplementation(async ([unique]: string[]) => answer(unique!, unique === 'first' ? 'keep' : 'free'));
    mocks.getItemDocument.mockReturnValue(new Promise((resolve) => (late = resolve)));
    const subject = condition('trash');
    await settled();

    current.setValue('second');
    await settled();
    late({ data: [{ variants: [{ state: 'Published' }] }] });
    await settled();

    expect(subject.permitted).toBe(true);
  });

  it('stays_permitted_when_the_rules_cannot_be_loaded', async () => {
    expect(await permittedFor('unpublish', 'unknown')).toBe(true);
  });

  it('stays_permitted_when_the_page_cannot_be_loaded', async () => {
    open();
    mocks.requestItems.mockResolvedValue({ error: new Error('down') });
    const subject = condition('unpublish');
    await settled();

    expect(subject.permitted).toBe(true);
  });

  it('A_late_answer_for_a_previous_page_is_ignored', async () => {
    const current = open('first');
    let late!: (response: unknown) => void;
    mocks.requestItems.mockImplementation(([unique]: string[]) =>
      unique === 'first'
        ? new Promise((resolve) => (late = resolve))
        : Promise.resolve(answer('second', 'free')),
    );
    const subject = condition('unpublish');

    current.setValue('second');
    await settled();
    late(answer('first', 'keep'));
    await settled();

    expect(subject.permitted).toBe(true);
  });

  /** What publish, unpublish and save and publish dispatch. */
  const reload = (unique: string, entityType = 'document') =>
    events.dispatchEvent(new UmbRequestReloadStructureForEntityEvent({ unique, entityType }));

  const reloadChildren = (entityType: string, unique: string | null) =>
    events.dispatchEvent(new UmbRequestReloadChildrenOfEntityEvent({ unique, entityType }));

  const opened = async (rule: ProtectedAction, state: string, type = 'keep') => {
    open();
    mocks.requestItems.mockResolvedValue(answer('page', type));
    serverState(state);
    const subject = condition(rule);
    await settled();
    return subject;
  };

  it('asks again after the page was published or unpublished', async () => {
    const subject = await opened('trash', 'Draft');
    expect(subject.permitted).toBe(true);

    serverState('Published');
    reload('page');
    await settled();
    expect(subject.permitted).toBe(false);

    serverState('Draft');
    reload('page');
    await settled();
    expect(subject.permitted).toBe(true);
  });

  // Bulk publish and unpublish, and publish with descendants, say nothing about the single pages.
  it.each([
    ['document', 'parent'],
    ['document-root', null],
  ])('asks again when children of a %s are reloaded, if the state matters', async (entityType, unique) => {
    const subject = await opened('trash', 'Draft');

    serverState('Published');
    reloadChildren(entityType, unique);
    await settled();

    expect(subject.permitted).toBe(false);
  });

  it('does not ask again when children are reloaded and the state does not matter', async () => {
    await opened('unpublish', 'Draft');
    await opened('trash', 'Draft', 'free');
    mocks.requestItems.mockClear();

    reloadChildren('document', 'parent');
    await settled();

    expect(mocks.requestItems).not.toHaveBeenCalled();
  });

  it('ignores events about other pages, other entity types and other document types', async () => {
    await opened('trash', 'Draft');

    reload('other');
    reload('page', 'media');
    reloadChildren('media', 'parent');
    events.dispatchEvent(new RulesSavedEvent('free', {}));
    await settled();

    expect(mocks.requestItems).toHaveBeenCalledTimes(1);
  });

  it('keeps its answer while it asks again', async () => {
    const subject = await opened('trash', 'Published');
    mocks.requestItems.mockReturnValue(new Promise(() => {}));

    reload('page');

    expect(mocks.requestItems).toHaveBeenCalledTimes(2);
    expect(subject.permitted).toBe(false);
  });

  it('is permitted when the page cannot be loaded the next time', async () => {
    const subject = await opened('trash', 'Published');
    mocks.requestItems.mockResolvedValue({ error: new Error('down') });

    reload('page');
    await settled();

    expect(subject.permitted).toBe(true);
  });

  /** A rules context that keeps what it loaded until a save is announced, listening after the condition does. */
  const cachingRules = (request: (uniques: string[]) => Promise<EffectiveRules[] | undefined>) => {
    const loader = new EffectiveRulesLoader(request, () => {});
    mocks.contexts.set(UMB_DOCTYPE_PROTECTION_RULES_CONTEXT, {
      forContentType: async (unique: string) => {
        await loader.load([unique]);
        return loader.get(unique);
      },
    });
    return () =>
      events.addEventListener(RulesSavedEvent.TYPE, (event) => loader.forget((event as RulesSavedEvent).unique));
  };

  const effective = (document: Record<string, boolean>): EffectiveRules[] => [
    { documentTypeKey: 'keep', document, properties: {}, containers: {} },
  ];

  it('takes the saved rules, also when it hears of the save before the rules context does', async () => {
    let document: Record<string, boolean> = {};
    const listen = cachingRules(async () => effective(document));
    const subject = await opened('unpublish', 'Draft');
    listen();
    expect(subject.permitted).toBe(true);

    document = { preventUnpublish: true };
    events.dispatchEvent(new RulesSavedEvent('keep', {}));
    await settled();

    expect(subject.permitted).toBe(false);
  });

  it('takes the saved rules when they were saved while loading', async () => {
    const answers: Array<(items: EffectiveRules[]) => void> = [];
    const listen = cachingRules(() => new Promise((resolve) => answers.push(resolve)));
    const subject = await opened('unpublish', 'Draft');
    listen();

    events.dispatchEvent(new RulesSavedEvent('keep', {}));
    await settled();
    answers[1](effective({ preventUnpublish: true }));
    answers[0](effective({}));
    await settled();

    expect(subject.permitted).toBe(false);
  });

  it('ignores rules that arrive late for a previous page', async () => {
    const current = open('first');
    let late!: (rules: unknown) => void;
    mocks.contexts.set(UMB_DOCTYPE_PROTECTION_RULES_CONTEXT, {
      forContentType: (type: string) =>
        type === 'keep' ? new Promise((resolve) => (late = resolve)) : Promise.resolve({ document: {} }),
    });
    mocks.requestItems.mockImplementation(async ([unique]: string[]) =>
      answer(unique!, unique === 'first' ? 'keep' : 'free'),
    );
    const subject = condition('unpublish');
    await settled();

    current.setValue('second');
    await settled();
    late({ document: { preventUnpublish: true } });
    await settled();

    expect(subject.permitted).toBe(true);
  });

  it('stops listening when destroyed', async () => {
    const subject = await opened('trash', 'Draft');

    subject.destroy();
    reload('page');
    events.dispatchEvent(new RulesSavedEvent('keep', {}));
    await settled();

    expect(mocks.requestItems).toHaveBeenCalledTimes(1);
  });

  it('is permitted again while the next page loads', async () => {
    const current = open('first');
    mocks.requestItems.mockResolvedValueOnce(answer('first', 'keep')).mockReturnValue(new Promise(() => {}));
    const subject = condition('unpublish');
    await settled();
    expect(subject.permitted).toBe(false);

    current.setValue('second');

    expect(subject.permitted).toBe(true);
  });
});
