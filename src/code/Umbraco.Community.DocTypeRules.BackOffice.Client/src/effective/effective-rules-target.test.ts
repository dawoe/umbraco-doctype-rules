import { describe, expect, it, vi } from 'vitest';
import type { UMB_BLOCK_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/block';
import type { UmbDocumentWorkspaceContext } from '@umbraco-cms/backoffice/document';
import { UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import type { UmbValidationContext } from '@umbraco-cms/backoffice/validation';
import { EffectiveRulesTarget, type RulesTargetSource } from './effective-rules-target.js';
import { PropertyRuleApplier } from './property-rule-applier.js';

vi.mock('@umbraco-cms/backoffice/variant', () => ({ UmbVariantId: class {} }));

type Value = { alias: string; culture?: string | null; segment?: string | null; value?: unknown };

const setup = (initial?: Value[]) => {
  const data = new UmbObjectState<{ values?: Value[] } | undefined>(initial && { values: initial });
  const source = {
    propertyViewGuard: { name: 'view' },
    propertyWriteGuard: { name: 'write' },
    structure: { name: 'structure' },
    values: data.asObservablePart((current) => current?.values),
    getValues: () => data.getValue()?.values,
  };
  let validation: UmbValidationContext | undefined;
  const target = new EffectiveRulesTarget('content', source as unknown as RulesTargetSource, () => validation);

  return {
    source,
    target,
    change: (values?: Value[]) => data.setValue(values && { values }),
    provide: (context: UmbValidationContext | undefined) => (validation = context),
  };
};

describe('effective rules target', () => {
  it("accepts Umbraco's document workspace and block element manager", () => {
    // Checked by the compiler in `npm run build`.
    const sources: RulesTargetSource[] = [] as Array<UmbDocumentWorkspaceContext | (typeof UMB_BLOCK_WORKSPACE_CONTEXT.TYPE)['content']>;

    expect(sources).toEqual([]);
  });

  it('gives the part, the guards, the structure and an applier', () => {
    const { source, target } = setup();

    expect(target.part).toBe('content');
    expect(target.propertyViewGuard).toBe(source.propertyViewGuard);
    expect(target.propertyWriteGuard).toBe(source.propertyWriteGuard);
    expect(target.structure).toBe(source.structure);
    expect(target.applier).toBeInstanceOf(PropertyRuleApplier);
  });

  it('getValue finds the invariant value', () => {
    const { target } = setup([
      { alias: 'other', culture: null, segment: null, value: 'no' },
      { alias: 'title', culture: 'en-US', segment: null, value: 'English' },
      { alias: 'title', culture: null, segment: null, value: 'invariant' },
      { alias: 'bare', value: 'without culture and segment' },
    ]);

    expect(target.getValue('title')).toBe('invariant');
    expect(target.getValue('title', null)).toBe('invariant');
    expect(target.getValue('bare')).toBe('without culture and segment');
  });

  it('getValue finds the value of a culture', () => {
    const { target } = setup([
      { alias: 'title', culture: 'da-DK', segment: null, value: 'dansk' },
      { alias: 'title', culture: 'en-US', segment: null, value: 'English' },
    ]);

    expect(target.getValue('title', 'en-US')).toBe('English');
    expect(target.getValue('title', 'nl-BE')).toBeUndefined();
    expect(target.getValue('title')).toBeUndefined();
  });

  it('ignores values with a segment', () => {
    const { target } = setup([
      { alias: 'title', culture: null, segment: 'vip', value: 'vip' },
      { alias: 'title', culture: null, segment: null, value: 'everyone' },
      { alias: 'only', culture: null, segment: 'vip', value: 'vip' },
    ]);

    expect(target.getValue('title')).toBe('everyone');
    expect(target.getValue('only')).toBeUndefined();
  });

  it('observeValue emits now and only when the value changes', () => {
    const { target, change } = setup([{ alias: 'title', culture: 'en-US', value: ['a'] }]);
    const seen: unknown[] = [];

    target.observeValue('title', 'en-US').subscribe((value) => seen.push(value));
    expect(seen).toEqual([['a']]);

    change([
      { alias: 'title', culture: 'en-US', value: ['a'] },
      { alias: 'title', culture: 'da-DK', value: ['b'] },
    ]);
    expect(seen).toEqual([['a']]);

    change([{ alias: 'title', culture: 'en-US', value: ['c'] }]);
    expect(seen).toEqual([['a'], ['c']]);
  });

  it('gives undefined before the data is there', () => {
    const { target, change } = setup();
    const seen: unknown[] = [];

    target.observeValue('title').subscribe((value) => seen.push(value));

    expect(target.getValue('title')).toBeUndefined();
    expect(seen).toEqual([undefined]);

    change([{ alias: 'title', value: 'here' }]);
    expect(seen).toEqual([undefined, 'here']);
  });

  it('validation follows the getter', () => {
    const { target, provide } = setup();
    const context = {} as UmbValidationContext;

    expect(target.validation).toBeUndefined();
    provide(context);
    expect(target.validation).toBe(context);
    provide(undefined);
    expect(target.validation).toBeUndefined();
  });
});
