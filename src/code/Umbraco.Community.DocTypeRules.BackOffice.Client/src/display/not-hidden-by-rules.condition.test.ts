import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbBooleanState, UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import type { EffectiveRules } from '../rules/types.js';
import type { DisplayRule } from './shown-by-rules.js';
import { NotHiddenByRulesCondition } from './not-hidden-by-rules.condition.js';

const mocks = vi.hoisted(() => ({ contexts: new Map<unknown, unknown>() }));

vi.mock('@umbraco-cms/backoffice/extension-registry', async () =>
  (await import('../rules/conditions/condition-base.stub.js')).stub(mocks.contexts),
);
vi.mock('../effective/effective-rules.context-token.js', () => ({ UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT: 'effective' }));

const rulesOf = (document?: Record<string, unknown>) => ({ document }) as unknown as EffectiveRules;
const condition = (rule: DisplayRule) =>
  new NotHiddenByRulesCondition({} as never, { config: { alias: 'DocTypeRules.Condition.NotHiddenByRules', rule } } as never);

describe('NotHiddenByRulesCondition', () => {
  beforeEach(() => mocks.contexts.clear());

  const editor = () => {
    const rules = new UmbObjectState<EffectiveRules | undefined>(undefined);
    const loadFailed = new UmbBooleanState(false);
    mocks.contexts.set('effective', { rules: rules.asObservable(), loadFailed: loadFailed.asObservable() });

    return { rules, loadFailed };
  };

  it('Is_not_permitted_before_the_rules_are_known', () => {
    editor();

    expect(condition('preview').permitted).toBe(false);
  });

  it('Is_permitted_once_rules_without_the_member_arrive', () => {
    const { rules } = editor();
    const subject = condition('preview');

    rules.setValue(rulesOf({}));

    expect(subject.permitted).toBe(true);
  });

  it('Is_not_permitted_when_the_type_hides_it', () => {
    const { rules } = editor();
    const preview = condition('preview');
    const links = condition('links');

    rules.setValue(rulesOf({ hidePreview: true }));

    expect(preview.permitted).toBe(false);
    expect(links.permitted).toBe(true);
  });

  it('Is_permitted_when_loading_failed', () => {
    const { loadFailed } = editor();
    const subject = condition('links');

    loadFailed.setValue(true);

    expect(subject.permitted).toBe(true);
  });

  it('Turns_off_when_the_rules_go_back_to_unknown', () => {
    const { rules } = editor();
    const subject = condition('links');
    rules.setValue(rulesOf({}));

    rules.setValue(undefined);
    expect(subject.permitted).toBe(false);

    rules.setValue(rulesOf({ hideLinks: true }));
    expect(subject.permitted).toBe(false);

    rules.setValue(undefined);
    rules.setValue(rulesOf({}));
    expect(subject.permitted).toBe(true);
  });

  it('Is_not_permitted_without_the_context', () => {
    expect(condition('preview').permitted).toBe(false);
  });
});
