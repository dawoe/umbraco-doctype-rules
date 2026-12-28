import { describe, expect, it, vi } from 'vitest';
import type { EffectiveRules } from '../rules/types.js';
import { applyGroupRules, GROUP_RULES_FEATURE, groupDecisions } from './group-decisions.js';

const rulesOf = (
  properties: EffectiveRules['properties'] = {},
  containers: EffectiveRules['containers'] = {},
): EffectiveRules => ({ documentTypeKey: 'type', document: {}, properties, containers });

describe('group decisions', () => {
  it.each([
    ['hidden', { hidden: true }, { propertyKey: 'p', view: false }],
    ['read-only', { readOnly: true }, { propertyKey: 'p', write: false }],
    ['hidden and read-only', { hidden: true, readOnly: true }, { propertyKey: 'p', view: false, write: false }],
  ])('denies what a %s property may not', (_, members, decision) => {
    expect(groupDecisions(rulesOf({ p: members })).decisions).toStrictEqual([decision]);
  });

  it.each([
    ['only canHide', { canHide: false }],
    ['both off', { hidden: false, readOnly: false }],
  ])('decides nothing for a property with %s', (_, members) => {
    expect(groupDecisions(rulesOf({ p: members })).decisions).toEqual([]);
  });

  it('wants the hidden tabs and groups gone', () => {
    const rules = rulesOf({}, { tab: { hidden: true }, group: { hidden: false }, other: {} });

    expect(groupDecisions(rules).containers).toEqual(['tab']);
  });

  it('is empty without rules', () => {
    expect(groupDecisions(undefined)).toEqual({ decisions: [], containers: [] });
  });
});

describe('applying group rules', () => {
  const target = () => ({ applier: { set: vi.fn(), removeContainers: vi.fn() } });

  it('sets the decisions and removes the containers', () => {
    const given = target();
    const onUnsupported = () => {};

    applyGroupRules(rulesOf({ p: { hidden: true } }, { tab: { hidden: true } }), given as never, onUnsupported);

    expect(given.applier.set).toHaveBeenCalledWith(GROUP_RULES_FEATURE, [{ propertyKey: 'p', view: false }]);
    expect(given.applier.removeContainers).toHaveBeenCalledWith(GROUP_RULES_FEATURE, ['tab'], { onUnsupported });
  });

  it('calls both without rules, to take away what it applied', () => {
    const given = target();

    applyGroupRules(undefined, given as never, () => {});

    expect(given.applier.set).toHaveBeenCalledWith(GROUP_RULES_FEATURE, []);
    expect(given.applier.removeContainers).toHaveBeenCalledWith(GROUP_RULES_FEATURE, [], expect.anything());
  });
});
