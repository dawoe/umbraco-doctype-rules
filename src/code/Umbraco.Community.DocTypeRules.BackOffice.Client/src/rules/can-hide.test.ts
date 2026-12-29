import { describe, expect, it } from 'vitest';
import { canHide, canHideContainer, canHideForGroups, containerHideBlock, hasMandatoryWhen } from './can-hide.js';

const withoutRules = () => undefined;
const mandatoryWhen = [{ trigger: 't', comparison: 'isEmpty' }];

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
        .map((id) => ({ unique: id, container: { id }, validation: { mandatory: id === mandatoryIn } })),
    };

    expect(canHideContainer(container, contentType, withoutRules)).toBe(expected);
  });

  it('ignores a mandatory property outside every container', () => {
    const contentType = {
      containers: [{ id: 'group', parent: null }],
      properties: [{ unique: 'p', container: null, validation: { mandatory: true } }],
    };

    expect(canHideContainer('group', contentType, withoutRules)).toBe(true);
  });
});

describe('hasMandatoryWhen', () => {
  it.each([
    ['no section', undefined, false],
    ['another rule', { showWhen: mandatoryWhen }, false],
    ['null', { mandatoryWhen: null }, false],
    ['an empty list', { mandatoryWhen: [] }, false],
    ['something else than a list', { mandatoryWhen: 'a' }, false],
    ['a condition', { mandatoryWhen }, true],
    ['a condition that cannot be used', { mandatoryWhen: [{ trigger: 'gone', comparison: 'newer' }] }, true],
  ])('%s gives %s', (_name, section, expected) => {
    expect(hasMandatoryWhen(section)).toBe(expected);
  });
});

describe('canHideForGroups', () => {
  it.each([
    [false, false, true],
    [false, true, false],
    [true, false, false],
    [true, true, false],
  ])('mandatory %s with a "mandatory when" rule %s gives %s', (mandatory, rule, expected) => {
    expect(canHideForGroups({ validation: { mandatory } }, rule ? { mandatoryWhen } : { hideForGroups: ['a'] })).toBe(expected);
  });
});

describe('containerHideBlock', () => {
  const contentType = (mandatory: string[] = []) => ({
    containers: [
      { id: 'tab', parent: null },
      { id: 'inTab', parent: { id: 'tab' } },
      { id: 'other', parent: null },
    ],
    properties: ['tab', 'inTab', 'other'].map((id) => ({
      unique: `p-${id}`,
      container: { id },
      validation: { mandatory: mandatory.includes(id) },
    })),
  });
  const ruleIn = (id: string) => (unique: string) => (unique === `p-${id}` ? { mandatoryWhen } : {});

  it.each([
    ['tab', 'tab', 'mandatoryWhen'],
    ['tab', 'inTab', 'mandatoryWhen'],
    ['inTab', 'inTab', 'mandatoryWhen'],
    ['inTab', 'tab', undefined],
    ['tab', 'other', undefined],
  ])('hiding %s with a "mandatory when" rule in %s gives %s', (container, ruleIsIn, expected) => {
    expect(containerHideBlock(container, contentType(), ruleIn(ruleIsIn))).toBe(expected);
    expect(canHideContainer(container, contentType(), ruleIn(ruleIsIn))).toBe(expected === undefined);
  });

  it('gives mandatory before a "mandatory when" rule', () => {
    expect(containerHideBlock('tab', contentType(['inTab']), ruleIn('tab'))).toBe('mandatory');
    expect(containerHideBlock('tab', contentType(['tab']), ruleIn('inTab'))).toBe('mandatory');
  });

  it('gives nothing for a tab without either', () => {
    expect(containerHideBlock('tab', contentType(['other']), withoutRules)).toBeUndefined();
  });
});
