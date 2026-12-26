import { describe, expect, it } from 'vitest';
import { protectionChange, readProtection } from './protection-members.js';

describe('protection members', () => {
  it('reads both switches as off when there are no rules', () => {
    expect(readProtection(undefined)).toEqual({ preventUnpublish: false, preventDelete: false });
    expect(readProtection({})).toEqual({ preventUnpublish: false, preventDelete: false });
  });

  it('reads a switch as on when its member is true', () => {
    expect(readProtection({ preventUnpublish: true })).toEqual({ preventUnpublish: true, preventDelete: false });
    expect(readProtection({ preventDelete: true })).toEqual({ preventUnpublish: false, preventDelete: true });
  });

  it.each(['true', 1])('does not count %j as on', (value) => {
    expect(readProtection({ preventUnpublish: value, preventDelete: value })).toEqual({
      preventUnpublish: false,
      preventDelete: false,
    });
  });

  it.each(['preventUnpublish', 'preventDelete'] as const)('sets %s when switched on and removes it when off', (member) => {
    expect(protectionChange(member, true)).toStrictEqual({ [member]: true });
    expect(protectionChange(member, false)).toStrictEqual({ [member]: undefined });
  });
});
