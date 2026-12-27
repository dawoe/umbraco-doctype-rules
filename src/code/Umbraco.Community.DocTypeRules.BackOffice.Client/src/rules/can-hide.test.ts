import { describe, expect, it } from 'vitest';
import { canHide, canHideContainer } from './can-hide.js';

// The same tables as `HideEligibilityTests` on the server: both sides have to decide alike.
describe('canHide', () => {
  it.each([
    [false, undefined, true],
    [false, '^[a-z]+$', true],
    [true, undefined, false],
    [true, '^[a-z]+$', false],
  ])('mandatory %s with pattern %s gives %s', (mandatory, regEx, expected) => {
    const propertyType = { validation: { mandatory, regEx } };

    expect(canHide(propertyType)).toBe(expected);
  });
});

describe('canHideContainer', () => {
  it.each([
    ['empty', 'group', true],
    ['group', undefined, true],
    ['group', 'group', false],
    ['tab', 'tab', false],
    ['tab', 'tab/group', false],
    ['tab/group', 'tab/group', false],
    ['tab/group', 'tab', true],
    ['tab', 'group', true],
    ['tab', 'tabTwo/group', true],
    ['group', 'tab/group', true],
  ])('hiding %s with a mandatory property in %s gives %s', (container, mandatoryIn, expected) => {
    const ids = ['empty', 'group', 'tab', 'tab/group', 'tabTwo', 'tabTwo/group'];
    const contentType = {
      containers: ids.map((id) => ({ id, parent: id.includes('/') ? { id: id.split('/')[0] } : null })),
      properties: ids
        .filter((id) => id !== 'empty')
        .map((id) => ({ container: { id }, validation: { mandatory: id === mandatoryIn } })),
    };

    expect(canHideContainer(container, contentType)).toBe(expected);
  });

  it('ignores a mandatory property outside every container', () => {
    const contentType = {
      containers: [{ id: 'group', parent: null }],
      properties: [{ container: null, validation: { mandatory: true } }],
    };

    expect(canHideContainer('group', contentType)).toBe(true);
  });
});
