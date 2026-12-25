import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbBooleanState } from '@umbraco-cms/backoffice/observable-api';
import { NotElementTypeCondition } from './not-element-type.condition.js';

const mocks = vi.hoisted(() => ({ contexts: new Map<unknown, unknown>() }));

vi.mock('@umbraco-cms/backoffice/extension-registry', async () => (await import('./condition-base.stub.js')).stub(mocks.contexts));
vi.mock('@umbraco-cms/backoffice/document-type', () => ({ UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT: 'document-type-workspace' }));

const condition = () => new NotElementTypeCondition({} as never, {} as never);

describe('NotElementTypeCondition', () => {
  beforeEach(() => mocks.contexts.clear());

  it('is permitted only while the document type is not an element type', () => {
    const isElement = new UmbBooleanState(undefined);
    mocks.contexts.set('document-type-workspace', { isElement: isElement.asObservable() });
    const subject = condition();

    expect(subject.permitted).toBe(false);
    isElement.setValue(false);
    expect(subject.permitted).toBe(true);
    isElement.setValue(true);
    expect(subject.permitted).toBe(false);
    isElement.setValue(false);
    expect(subject.permitted).toBe(true);
  });

  it('is not permitted without a document type workspace', () => {
    expect(condition().permitted).toBe(false);
  });
});
