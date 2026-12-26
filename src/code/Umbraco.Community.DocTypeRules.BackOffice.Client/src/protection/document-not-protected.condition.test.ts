import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbObjectState, UmbStringState } from '@umbraco-cms/backoffice/observable-api';
import type { ProtectedAction } from './action-permitted.js';
import { DocumentNotProtectedCondition } from './document-not-protected.condition.js';
import { UMB_DOCTYPE_PROTECTION_RULES_CONTEXT } from './protection-rules.context-token.js';

const mocks = vi.hoisted(() => ({ contexts: new Map<unknown, unknown>(), requestItems: vi.fn() }));

vi.mock('@umbraco-cms/backoffice/extension-registry', async () =>
  (await import('../rules/conditions/condition-base.stub.js')).stub(mocks.contexts),
);
vi.mock('@umbraco-cms/backoffice/context-api', () => ({ UmbContextToken: class {} }));
vi.mock('@umbraco-cms/backoffice/entity', () => ({ UMB_ENTITY_CONTEXT: 'entity' }));
vi.mock('@umbraco-cms/backoffice/document', () => ({
  UMB_DOCUMENT_ENTITY_TYPE: 'document',
  UmbDocumentItemRepository: class {
    requestItems = mocks.requestItems;
  },
}));

type Item = { unique: string; documentType: { unique: string }; variants: Array<{ state: string }> };

const item = (unique: string, type: string, state = 'Draft'): Item => ({
  unique,
  documentType: { unique: type },
  variants: [{ state }],
});

const answer = (found: Item) => {
  const items = new UmbObjectState<Item[]>([found]);
  return { data: [found], asObservable: () => items.asObservable(), items };
};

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
  beforeEach(() => {
    mocks.contexts.clear();
    mocks.requestItems.mockReset();
    types = { free: {}, keep: { preventUnpublish: true }, stay: { preventDelete: true } };
    mocks.contexts.set(UMB_DOCTYPE_PROTECTION_RULES_CONTEXT, {
      forContentType: async (unique: string) => types[unique] && { document: types[unique] },
    });
  });

  const permittedFor = async (rule: ProtectedAction, type: string, state = 'Draft') => {
    open();
    mocks.requestItems.mockResolvedValue(answer(item('page', type, state)));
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

  it('follows the page when it is published and unpublished', async () => {
    open();
    const response = answer(item('page', 'keep'));
    mocks.requestItems.mockResolvedValue(response);
    const subject = condition('trash');
    await settled();

    response.items.setValue([item('page', 'keep', 'Published')]);
    expect(subject.permitted).toBe(false);
    response.items.setValue([item('page', 'keep')]);
    expect(subject.permitted).toBe(true);
  });

  it('stays_permitted_when_the_rules_cannot_be_loaded', async () => {
    expect(await permittedFor('unpublish', 'unknown')).toBe(true);
  });

  it('stays_permitted_when_the_page_cannot_be_loaded', async () => {
    open();
    mocks.requestItems.mockResolvedValue({ error: new Error('down'), asObservable: () => undefined });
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
        : Promise.resolve(answer(item('second', 'free'))),
    );
    const subject = condition('unpublish');

    current.setValue('second');
    await settled();
    late(answer(item('first', 'keep')));
    await settled();

    expect(subject.permitted).toBe(true);
  });

  it('is permitted again while the next page loads, and no longer follows the previous one', async () => {
    const current = open('first');
    const first = answer(item('first', 'keep'));
    mocks.requestItems.mockResolvedValueOnce(first).mockReturnValue(new Promise(() => {}));
    const subject = condition('unpublish');
    await settled();
    expect(subject.permitted).toBe(false);

    current.setValue('second');
    first.items.setValue([item('first', 'keep', 'Published')]);

    expect(subject.permitted).toBe(true);
  });
});
