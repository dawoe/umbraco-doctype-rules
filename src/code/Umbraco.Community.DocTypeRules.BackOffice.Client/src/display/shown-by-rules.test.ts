import { describe, expect, it } from 'vitest';
import type { EffectiveRules } from '../rules/types.js';
import { shownByRules } from './shown-by-rules.js';

const rules = (document?: Record<string, unknown>) => ({ document }) as unknown as EffectiveRules;

describe('shownByRules', () => {
  it.each(['preview', 'links'] as const)('waits with %s while the rules are not known', (rule) => {
    expect(shownByRules(rule, undefined, false)).toBe(false);
  });

  it.each(['preview', 'links'] as const)('shows %s when the type has no document rules', (rule) => {
    expect(shownByRules(rule, rules(), false)).toBe(true);
    expect(shownByRules(rule, rules({}), false)).toBe(true);
  });

  it('hides only the preview button when the type hides preview', () => {
    expect(shownByRules('preview', rules({ hidePreview: true }), false)).toBe(false);
    expect(shownByRules('links', rules({ hidePreview: true }), false)).toBe(true);
  });

  it('hides only the links box when the type hides links', () => {
    expect(shownByRules('links', rules({ hideLinks: true }), false)).toBe(false);
    expect(shownByRules('preview', rules({ hideLinks: true }), false)).toBe(true);
  });

  it.each(['preview', 'links'] as const)('shows %s when its member is false', (rule) => {
    expect(shownByRules(rule, rules({ hidePreview: false, hideLinks: false }), false)).toBe(true);
  });

  it.each(['preview', 'links'] as const)('shows %s when the rules could not be loaded', (rule) => {
    expect(shownByRules(rule, undefined, true)).toBe(true);
  });

  // The context sets the rules and the failure in two steps: known rules count, whatever an earlier load did.
  it('goes by the rules when they are known, also while an earlier failure is still set', () => {
    expect(shownByRules('preview', rules({ hidePreview: true }), true)).toBe(false);
    expect(shownByRules('links', rules({ hidePreview: true }), true)).toBe(true);
  });
});
