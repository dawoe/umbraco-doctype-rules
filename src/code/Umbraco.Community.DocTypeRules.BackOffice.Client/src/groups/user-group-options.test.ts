import { describe, expect, it } from 'vitest';
import { toggleUserGroup, userGroupOptions } from './user-group-options.js';

const unknownLabel = (alias: string) => `${alias} (unknown)`;

describe('userGroupOptions', () => {
  it('lists every group in the order given, then the stored aliases without a group', () => {
    const groups = [
      { alias: 'writer', name: 'Writers' },
      { alias: 'editor', name: 'Editors' },
    ];

    expect(userGroupOptions(groups, ['gone', 'Editor'], unknownLabel)).toEqual([
      { alias: 'writer', label: 'Writers', selected: false, unknown: false },
      { alias: 'editor', label: 'Editors', selected: true, unknown: false },
      { alias: 'gone', label: 'gone (unknown)', selected: true, unknown: true },
    ]);
  });
});

describe('toggleUserGroup', () => {
  it('adds an alias after the ones that are there', () => {
    expect(toggleUserGroup(['a'], 'b', true)).toEqual(['a', 'b']);
  });

  it('removes an alias ignoring case and gives undefined when nothing is left', () => {
    expect(toggleUserGroup(['a'], 'A', false)).toBeUndefined();
  });

  it('keeps the order of the other aliases', () => {
    expect(toggleUserGroup(['a', 'b', 'c'], 'B', false)).toEqual(['a', 'c']);
  });

  it('starts a list when nothing is stored', () => {
    expect(toggleUserGroup(undefined, 'a', true)).toEqual(['a']);
    expect(toggleUserGroup(undefined, 'a', false)).toBeUndefined();
  });

  it('changes nothing when the alias to add is there', () => {
    expect(toggleUserGroup(['a', 'b'], 'A', true)).toEqual(['a', 'b']);
  });
});
