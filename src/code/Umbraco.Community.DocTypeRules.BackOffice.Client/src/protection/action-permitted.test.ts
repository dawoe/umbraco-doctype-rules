import { describe, expect, it } from 'vitest';
import { isActionPermitted, isPublished, type ProtectedAction } from './action-permitted.js';

describe('isActionPermitted', () => {
  // preventUnpublish, preventDelete, published, then what is permitted of unpublish, trash and delete.
  it.each([
    [false, false, false, true, true, true],
    [false, false, true, true, true, true],
    [false, true, false, true, false, false],
    [false, true, true, true, false, false],
    [true, false, false, false, true, true],
    [true, false, true, false, false, true],
    [true, true, false, false, false, false],
    [true, true, true, false, false, false],
  ])(
    'preventUnpublish %s, preventDelete %s, published %s',
    (preventUnpublish, preventDelete, published, unpublish, trash, remove) => {
      const state = { preventUnpublish, preventDelete, published };
      const permitted = (action: ProtectedAction) => isActionPermitted(action, state);

      expect([permitted('unpublish'), permitted('trash'), permitted('delete')]).toEqual([unpublish, trash, remove]);
    },
  );
});

describe('isPublished', () => {
  it.each(['Published', 'PublishedPendingChanges'])('is true when a variant is %s', (state) => {
    expect(isPublished([{ state: 'Draft' }, { state }])).toBe(true);
  });

  it.each(['Draft', 'NotCreated', null, undefined])('is false for a variant that is %s', (state) => {
    expect(isPublished([{ state }])).toBe(false);
  });

  it('is false without variants', () => {
    expect(isPublished([])).toBe(false);
  });
});
