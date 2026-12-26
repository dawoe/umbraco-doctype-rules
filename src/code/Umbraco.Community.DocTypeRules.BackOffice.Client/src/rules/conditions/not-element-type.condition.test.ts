import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbObjectState, UmbStringState } from '@umbraco-cms/backoffice/observable-api';
import { NotElementTypeCondition } from './not-element-type.condition.js';

const mocks = vi.hoisted(() => ({ contexts: new Map<unknown, unknown>() }));

vi.mock('@umbraco-cms/backoffice/extension-registry', async () => (await import('./condition-base.stub.js')).stub(mocks.contexts));
vi.mock('@umbraco-cms/backoffice/document-type', () => ({ UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT: 'document-type-workspace' }));

type Owner = { unique: string; isElement: boolean };

const condition = () => new NotElementTypeCondition({} as never, {} as never);

describe('NotElementTypeCondition', () => {
  beforeEach(() => mocks.contexts.clear());

  const open = (initial: boolean | undefined, unique = 'a') => {
    const current = new UmbStringState<string | undefined>(unique);
    const owner = new UmbObjectState<Owner | undefined>(initial === undefined ? undefined : { unique, isElement: initial });
    mocks.contexts.set('document-type-workspace', {
      unique: current.asObservable(),
      // What Umbraco offers next to these, and what goes stale while the next type loads.
      isElement: owner.asObservablePart((x) => x?.isElement),
      structure: { ownerContentType: owner.asObservable() },
    });
    const isElement = (value: boolean) => owner.setValue({ unique: current.getValue()!, isElement: value });

    return { current, owner, isElement, subject: condition() };
  };

  it('is permitted once the document type is known not to be an element type', () => {
    const { isElement, subject } = open(undefined);

    expect(subject.permitted).toBe(false);
    isElement(false);
    expect(subject.permitted).toBe(true);
  });

  // Umbraco cannot take a workspace view away and give it back, so the view handles element types itself.
  it('stays permitted when the type is made an element type afterwards, and back', () => {
    const { owner, isElement, subject } = open(false);

    for (const value of [true, false, true]) {
      isElement(value);
      expect(subject.permitted).toBe(true);
    }
    owner.setValue(undefined);
    expect(subject.permitted).toBe(true);
  });

  it('is never permitted for a type that is an element type from the start', () => {
    expect(open(true).subject.permitted).toBe(false);
  });

  // While the next document type loads, Umbraco's workspace still has the previous one.
  it('does not take the answer of another document type', () => {
    const { current, owner, subject } = open(undefined, 'b');
    owner.setValue({ unique: 'a', isElement: false });

    expect(subject.permitted).toBe(false);
    owner.setValue({ unique: current.getValue()!, isElement: true });
    expect(subject.permitted).toBe(false);
  });

  it('is permitted once the current document type reports that it is not an element type', () => {
    const { owner, subject } = open(undefined, 'b');
    owner.setValue({ unique: 'a', isElement: false });
    owner.setValue({ unique: 'b', isElement: false });

    expect(subject.permitted).toBe(true);
  });

  // A new document type: Umbraco has the scaffold before the workspace has its unique.
  it('is permitted when the unique follows the document type', () => {
    const { current, owner, subject } = open(undefined);
    current.setValue(undefined);
    owner.setValue({ unique: 'new', isElement: false });

    expect(subject.permitted).toBe(false);
    current.setValue('new');
    expect(subject.permitted).toBe(true);
  });

  it('is not permitted without a document type workspace', () => {
    expect(condition().permitted).toBe(false);
  });
});
