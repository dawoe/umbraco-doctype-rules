import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbBooleanState } from '@umbraco-cms/backoffice/observable-api';
import { NotElementTypeCondition } from './not-element-type.condition.js';

const mocks = vi.hoisted(() => ({ contexts: new Map<unknown, unknown>() }));

vi.mock('@umbraco-cms/backoffice/extension-registry', async () => (await import('./condition-base.stub.js')).stub(mocks.contexts));
vi.mock('@umbraco-cms/backoffice/document-type', () => ({ UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT: 'document-type-workspace' }));

const condition = () => new NotElementTypeCondition({} as never, {} as never);

describe('NotElementTypeCondition', () => {
  beforeEach(() => mocks.contexts.clear());

  const open = (initial: boolean | undefined) => {
    const isElement = new UmbBooleanState(initial);
    mocks.contexts.set('document-type-workspace', { isElement: isElement.asObservable() });

    return { isElement, subject: condition() };
  };

  it('is permitted once the document type is known not to be an element type', () => {
    const { isElement, subject } = open(undefined);

    expect(subject.permitted).toBe(false);
    isElement.setValue(false);
    expect(subject.permitted).toBe(true);
  });

  // Umbraco cannot take a workspace view away and give it back, so the view handles element types itself.
  it('stays permitted when the type is made an element type afterwards, and back', () => {
    const { isElement, subject } = open(false);

    for (const value of [true, false, true, undefined]) {
      isElement.setValue(value);
      expect(subject.permitted).toBe(true);
    }
  });

  it('is never permitted for a type that is an element type from the start', () => {
    expect(open(true).subject.permitted).toBe(false);
  });

  it('is not permitted without a document type workspace', () => {
    expect(condition().permitted).toBe(false);
  });
});
