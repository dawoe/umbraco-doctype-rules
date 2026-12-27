import { describe, expect, it } from 'vitest';
import { creationChange, readCreation } from './creation-members.js';

const none = { mode: undefined, boundaryTypes: [] };

describe('creation members', () => {
  it('reads no restriction when there are no rules', () => {
    expect(readCreation(undefined)).toEqual(none);
    expect(readCreation({})).toEqual(none);
  });

  it.each(['onceInCms', 'onceUnderParent'])('reads %s without boundary types', (mode) => {
    expect(readCreation({ creation: { mode, boundaryTypes: ['a'] } })).toEqual({ mode, boundaryTypes: [] });
  });

  it('reads once under an ancestor with its boundary types', () => {
    expect(readCreation({ creation: { mode: 'onceUnderAncestor', boundaryTypes: ['a', 'b'] } })).toEqual({
      mode: 'onceUnderAncestor',
      boundaryTypes: ['a', 'b'],
    });
  });

  it.each([null, 'onceInCms', 1, [], {}, { mode: 'twice' }, { mode: 1, boundaryTypes: ['a'] }])(
    'reads %j as no restriction',
    (creation) => {
      expect(readCreation({ creation })).toEqual(none);
    },
  );

  it.each([undefined, null, 'a'])('reads boundary types %j as none chosen', (boundaryTypes) => {
    expect(readCreation({ creation: { mode: 'onceUnderAncestor', boundaryTypes } }).boundaryTypes).toEqual([]);
  });

  it('leaves out boundary types that are not text', () => {
    expect(readCreation({ creation: { mode: 'onceUnderAncestor', boundaryTypes: ['a', 1, null] } }).boundaryTypes).toEqual([
      'a',
    ]);
  });

  it('removes the member without a restriction', () => {
    expect(creationChange({ mode: undefined, boundaryTypes: ['a'] })).toStrictEqual({ creation: undefined });
  });

  it.each(['onceInCms', 'onceUnderParent'] as const)('drops the boundary types for %s', (mode) => {
    expect(creationChange({ mode, boundaryTypes: ['a'] })).toStrictEqual({ creation: { mode } });
  });

  it('keeps the boundary types for once under an ancestor', () => {
    expect(creationChange({ mode: 'onceUnderAncestor', boundaryTypes: ['a'] })).toStrictEqual({
      creation: { mode: 'onceUnderAncestor', boundaryTypes: ['a'] },
    });
  });
});
