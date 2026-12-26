import { beforeEach, describe, expect, it, vi } from 'vitest';
import { InDocumentTypeCondition } from './in-document-type.condition.js';

const mocks = vi.hoisted(() => ({ contexts: new Map<unknown, unknown>(), passed: [] as unknown[] }));

vi.mock('@umbraco-cms/backoffice/extension-registry', async () =>
  (await import('./condition-base.stub.js')).stub(mocks.contexts, mocks.passed),
);
vi.mock('@umbraco-cms/backoffice/content-type', () => ({ UMB_CONTENT_TYPE_WORKSPACE_CONTEXT: 'content-type-workspace' }));
vi.mock('@umbraco-cms/backoffice/document-type', () => ({ UMB_DOCUMENT_TYPE_ENTITY_TYPE: 'document-type' }));

const permittedIn = (entityType?: string) => {
  if (entityType) {
    mocks.contexts.set('content-type-workspace', { getEntityType: () => entityType });
  }
  return new InDocumentTypeCondition({} as never, {} as never).permitted;
};

describe('InDocumentTypeCondition', () => {
  beforeEach(() => {
    mocks.contexts.clear();
    mocks.passed.length = 0;
  });

  it('is permitted inside a document type workspace', () => {
    expect(permittedIn('document-type')).toBe(true);
    // The property type workspace is a workspace itself and would otherwise be the answer.
    expect(mocks.passed).toEqual(['content-type-workspace']);
  });

  it.each(['media-type', 'member-type'])('is not permitted inside a %s workspace', (entityType) => {
    expect(permittedIn(entityType)).toBe(false);
  });

  it('is not permitted without a content type workspace', () => {
    expect(permittedIn()).toBe(false);
  });
});
