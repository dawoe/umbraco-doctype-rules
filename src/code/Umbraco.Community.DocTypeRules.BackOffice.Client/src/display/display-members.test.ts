import { describe, expect, it } from 'vitest';
import { displayChange, readDisplay } from './display-members.js';

describe('display members', () => {
  it('reads both switches as off when there are no rules', () => {
    expect(readDisplay(undefined)).toEqual({ hidePreview: false, hideLinks: false });
    expect(readDisplay({})).toEqual({ hidePreview: false, hideLinks: false });
  });

  it('reads a switch as on when its member is true', () => {
    expect(readDisplay({ hidePreview: true })).toEqual({ hidePreview: true, hideLinks: false });
    expect(readDisplay({ hideLinks: true })).toEqual({ hidePreview: false, hideLinks: true });
  });

  it.each(['true', 1])('does not count %j as on', (value) => {
    expect(readDisplay({ hidePreview: value, hideLinks: value })).toEqual({ hidePreview: false, hideLinks: false });
  });

  it.each(['hidePreview', 'hideLinks'] as const)('sets %s when switched on and removes it when off', (member) => {
    expect(displayChange(member, true)).toStrictEqual({ [member]: true });
    expect(displayChange(member, false)).toStrictEqual({ [member]: undefined });
  });
});
