import { describe, expect, expectTypeOf, it } from 'vitest';
import type { RuleConditionModel } from '../api/types.gen.js';
import type { ConditionComparison, TriggerKind } from './trigger-kinds.js';
import en from '../localization/en.js';
import {
  chooseComparison,
  chooseTrigger,
  choiceOf,
  comparisonChoices,
  completeCondition,
  fitToKind,
  fitToTrigger,
  incompleteHint,
  isStale,
  optionsOf,
  readCondition,
  readShowWhen,
  shownChoices,
  triggerCandidates,
  triggerProperties,
  valueInputOf,
  writeCondition,
  writeShowWhen,
  type StoredCondition,
  type TriggerProperty,
  type ValueInput,
} from './condition-control.js';

const property = (unique: string, varies: Partial<TriggerProperty> = {}): TriggerProperty => ({
  unique,
  alias: unique,
  name: unique,
  variesByCulture: false,
  variesBySegment: false,
  ...varies,
});

const choice = (kind: TriggerKind, key: string) => comparisonChoices(kind).find((known) => known.key === key)!;

describe('readShowWhen', () => {
  it('gives the condition of a property', () => {
    const condition = { trigger: 't', comparison: 'equals', value: 'abc' };

    expect(readShowWhen({ showWhen: [condition] })).toEqual(condition);
  });

  it('gives a condition without a value without one', () => {
    expect(readShowWhen({ showWhen: [{ trigger: 't', comparison: 'isEmpty', value: null }] })).toEqual({
      trigger: 't',
      comparison: 'isEmpty',
    });
  });

  it.each([
    ['no rules', {}],
    ['null', { showWhen: null }],
    ['something else than a list', { showWhen: { trigger: 't', comparison: 'equals' } }],
    ['an empty list', { showWhen: [] }],
    ['an empty item', { showWhen: [null] }],
    ['an item without a trigger', { showWhen: [{ comparison: 'equals', value: 'a' }] }],
    ['an item with an unknown comparison', { showWhen: [{ trigger: 't', comparison: 'startsWith' }] }],
  ])('gives nothing for %s', (_name, section) => {
    expect(readShowWhen(section)).toBeUndefined();
  });
});

describe('writeShowWhen', () => {
  it('stores the condition as the only one', () => {
    const condition: StoredCondition = { trigger: 't', comparison: 'isEmpty' };

    expect(writeShowWhen(condition)).toEqual({ showWhen: [condition] });
  });

  it('removes the member when there is no condition', () => {
    expect(writeShowWhen(undefined)).toStrictEqual({ showWhen: undefined });
  });
});

describe('readCondition and writeCondition', () => {
  const mandatory: StoredCondition = { trigger: 'm', comparison: 'isNotEmpty' };
  const shown: StoredCondition = { trigger: 's', comparison: 'equals', value: 'abc' };

  it('read the member they are asked for and ignore the other', () => {
    const both = { showWhen: [shown], mandatoryWhen: [mandatory] };

    expect(readCondition(both, 'mandatoryWhen')).toEqual(mandatory);
    expect(readCondition(both, 'showWhen')).toEqual(shown);
    expect(readCondition({ showWhen: [shown] }, 'mandatoryWhen')).toBeUndefined();
    expect(readCondition({ mandatoryWhen: [mandatory] }, 'showWhen')).toBeUndefined();
  });

  it('write only the member they are asked for', () => {
    expect(writeCondition('mandatoryWhen', mandatory)).toStrictEqual({ mandatoryWhen: [mandatory] });
    expect(writeCondition('mandatoryWhen', undefined)).toStrictEqual({ mandatoryWhen: undefined });
  });
});

describe('triggerProperties', () => {
  const stored = { ...property('p', { variesByCulture: true, variesBySegment: true }), dataType: { unique: 'd' } };

  it('gives the properties of the type and its compositions', () => {
    const types = [{ properties: [stored] }, { properties: [{ ...property('q'), dataType: { unique: 'e' } }] }];

    expect(triggerProperties(types, { variesByCulture: true, variesBySegment: true })).toEqual([
      property('p', { variesByCulture: true, variesBySegment: true, dataTypeUnique: 'd' }),
      property('q', { dataTypeUnique: 'e' }),
    ]);
  });

  it('lets a property vary only when the type does, like the server', () => {
    expect(triggerProperties([{ properties: [stored] }], { variesByCulture: false, variesBySegment: false })).toEqual([
      property('p', { dataTypeUnique: 'd' }),
    ]);
  });
});

describe('triggerCandidates', () => {
  const uniques = (own: Partial<TriggerProperty>, others: TriggerProperty[]) =>
    triggerCandidates(property('own', own), [property('own', own), ...others]).map((candidate) => candidate.unique);

  it('leaves out the property itself and keeps the order', () => {
    expect(uniques({}, [property('b'), property('a')])).toEqual(['b', 'a']);
  });

  it('gives nothing to a property that varies by segment', () => {
    expect(uniques({ variesBySegment: true }, [property('a')])).toEqual([]);
  });

  it('leaves out a trigger that varies by segment', () => {
    expect(uniques({}, [property('a', { variesBySegment: true }), property('b')])).toEqual(['b']);
  });

  it('leaves out a trigger that varies by culture when the property does not', () => {
    expect(uniques({}, [property('a', { variesByCulture: true }), property('b')])).toEqual(['b']);
  });

  it('offers every trigger without segments to a property that varies by culture', () => {
    expect(uniques({ variesByCulture: true }, [property('a', { variesByCulture: true }), property('b')])).toEqual(['a', 'b']);
  });
});

describe('comparisonChoices', () => {
  it('makes "is on" and "is off" of a toggle', () => {
    expect(comparisonChoices('boolean')).toEqual([
      { key: 'on', label: 'docTypeRules_showWhenOn', comparison: 'equals', value: 'true' },
      { key: 'off', label: 'docTypeRules_showWhenOff', comparison: 'equals', value: 'false' },
    ]);
  });

  it.each<[TriggerKind, ConditionComparison[]]>([
    ['text', ['equals', 'notEquals', 'isEmpty', 'isNotEmpty']],
    ['number', ['equals', 'notEquals', 'isEmpty', 'isNotEmpty']],
    ['list', ['contains', 'notContains', 'isEmpty', 'isNotEmpty']],
    ['other', ['isEmpty', 'isNotEmpty']],
  ])('gives %s one choice per comparison', (kind, comparisons) => {
    expect(comparisonChoices(kind).map(({ key, comparison }) => [key, comparison])).toEqual(
      comparisons.map((comparison) => [comparison, comparison]),
    );
  });

  it('has a text for every choice', () => {
    const texts = Object.keys(en.docTypeRules as object).map((key) => `docTypeRules_${key}`);
    const labels = (['boolean', 'text', 'number', 'list', 'other'] as const).flatMap((kind) =>
      comparisonChoices(kind).map(({ label }) => label),
    );

    expect(labels.filter((label) => !texts.includes(label))).toEqual([]);
  });
});

describe('choiceOf', () => {
  it.each([
    ['true', 'on'],
    ['false', 'off'],
  ])('a toggle that equals %s is %s', (value, key) => {
    expect(choiceOf('boolean', { trigger: 't', comparison: 'equals', value })?.key).toBe(key);
  });

  it('finds the comparison of the other kinds', () => {
    expect(choiceOf('text', { trigger: 't', comparison: 'notEquals', value: 'a' })?.key).toBe('notEquals');
  });

  it('gives nothing without a condition, or for a comparison the kind does not allow', () => {
    expect(choiceOf('text', undefined)).toBeUndefined();
    expect(choiceOf('list', { trigger: 't', comparison: 'equals', value: 'a' })).toBeUndefined();
    expect(choiceOf('boolean', { trigger: 't', comparison: 'equals', value: 'abc' })).toBeUndefined();
  });
});

describe('valueInputOf', () => {
  it.each<[TriggerKind, ConditionComparison, ValueInput]>([
    ['boolean', 'equals', 'none'],
    ['text', 'equals', 'text'],
    ['text', 'notEquals', 'text'],
    ['text', 'isEmpty', 'none'],
    ['number', 'equals', 'number'],
    ['number', 'isNotEmpty', 'none'],
    ['list', 'contains', 'options'],
    ['list', 'notContains', 'options'],
    ['list', 'isEmpty', 'none'],
    ['other', 'isEmpty', 'none'],
  ])('%s with %s: %s', (kind, comparison, expected) => {
    expect(valueInputOf(kind, comparison)).toBe(expected);
  });
});

describe('optionsOf', () => {
  const values = (value: unknown) => [{ alias: 'multiple', value: true }, { alias: 'items', value }];
  const red = { value: 'red', label: 'red' };

  it('reads a list of texts', () => {
    expect(optionsOf(values(['red', 'blue']))).toEqual([red, { value: 'blue', label: 'blue' }]);
  });

  it('reads a list of names and values', () => {
    expect(optionsOf(values([{ name: 'Red', value: 'red' }]))).toEqual([{ value: 'red', label: 'Red' }]);
  });

  it('marks a stored option that is gone', () => {
    expect(optionsOf(values(['red']), 'green')).toEqual([red, { value: 'green', label: 'green', missing: true }]);
  });

  it.each(['red', '', null, undefined])('adds nothing for the stored value %j', (stored) => {
    expect(optionsOf(values(['red']), stored)).toEqual([red]);
  });

  it('skips items that cannot be chosen', () => {
    expect(optionsOf(values([null, 1, '', { name: 'No value' }, 'red']))).toEqual([red]);
  });

  it.each([
    ['no data type values', undefined],
    ['no items', [{ alias: 'group', value: 'default' }]],
    ['items that are not a list', values('red')],
    ['an empty list', values([])],
  ])('gives nothing with %s, also with a stored value', (_name, dataTypeValues) => {
    expect(optionsOf(dataTypeValues, 'green')).toEqual([]);
  });
});

describe('editing a condition', () => {
  const edited = { trigger: 'a', comparison: 'equals', value: 'abc', kind: 'text' } as const;

  it('keeps the comparison and the value when the new trigger is of the same kind', () => {
    expect(completeCondition(fitToKind(chooseTrigger(edited, 'b'), 'text'))).toEqual({
      trigger: 'b',
      comparison: 'equals',
      value: 'abc',
    });
  });

  it('drops them when it is of another kind, also when that kind has the same comparison', () => {
    expect(fitToKind(chooseTrigger(edited, 'b'), 'number')).toEqual({ trigger: 'b', kind: 'number' });
  });

  it('compares with the kind they were chosen for when the trigger changes twice', () => {
    expect(fitToKind(chooseTrigger(chooseTrigger(edited, 'b'), 'c'), 'boolean')).toEqual({ trigger: 'c', kind: 'boolean' });
  });

  it('drops them when the kind of the previous trigger is not known', () => {
    expect(chooseTrigger({ trigger: 'gone', comparison: 'equals', value: 'abc' }, 'b')).toEqual({ trigger: 'b' });
  });

  it('keeps a stored condition when the kind of its trigger becomes known', () => {
    const stored: StoredCondition = { trigger: 'a', comparison: 'equals', value: 'abc' };

    expect(fitToKind(stored, 'text')).toEqual(edited);
    expect(fitToKind(stored, 'list')).toEqual({ ...edited, kind: 'list' });
  });

  it('is not complete without a comparison, a needed value or a known kind', () => {
    expect(completeCondition(undefined)).toBeUndefined();
    expect(completeCondition({ trigger: 'a', kind: 'text' })).toBeUndefined();
    expect(completeCondition({ trigger: 'a', kind: 'text', comparison: 'equals' })).toBeUndefined();
    expect(completeCondition({ trigger: 'a', kind: 'text', comparison: 'equals', value: ' ' })).toBeUndefined();
    expect(completeCondition({ trigger: 'a', comparison: 'isEmpty' })).toBeUndefined();
  });

  it('is not complete with a comparison the kind does not allow', () => {
    expect(completeCondition({ ...edited, kind: 'list' })).toBeUndefined();
  });

  it.each([
    ['1.5', true],
    ['-2', true],
    [' 5 ', true],
    ['1e28', true],
    ['1e30', false],
    ['0x10', false],
    ['1,5', false],
    ['abc', false],
  ])('takes %s as a number: %s', (value, complete) => {
    expect(completeCondition({ trigger: 'a', kind: 'number', comparison: 'equals', value }) !== undefined).toBe(complete);
  });

  it('has no value member for a comparison that takes none', () => {
    const condition = completeCondition(chooseComparison(edited, choice('text', 'isEmpty')));

    expect(condition).toStrictEqual({ trigger: 'a', comparison: 'isEmpty' });
  });

  it('keeps the value when another comparison needs one too', () => {
    expect(completeCondition(chooseComparison(edited, choice('text', 'notEquals')))).toEqual({
      trigger: 'a',
      comparison: 'notEquals',
      value: 'abc',
    });
  });

  it('stores the value of a toggle with the choice', () => {
    expect(completeCondition(chooseComparison({ trigger: 'a', kind: 'boolean' }, choice('boolean', 'off')))).toEqual({
      trigger: 'a',
      comparison: 'equals',
      value: 'false',
    });
  });
});

describe('shownChoices', () => {
  it('gives the choices of a known kind', () => {
    expect(shownChoices('list', { trigger: 'a', comparison: 'isEmpty' })).toEqual(comparisonChoices('list'));
  });

  it('still gives the stored comparison when the kind is not known, as for a deleted trigger', () => {
    expect(shownChoices(undefined, { trigger: 'gone', comparison: 'notEquals', value: 'a' })).toEqual([
      { key: 'notEquals', label: 'docTypeRules_showWhenNotEquals', comparison: 'notEquals' },
    ]);
    expect(shownChoices(undefined, { trigger: 'gone' })).toEqual([]);
  });

  it.each<[TriggerKind, StoredCondition]>([
    ['list', { trigger: 'a', comparison: 'equals', value: 'abc' }],
    ['boolean', { trigger: 'a', comparison: 'equals', value: 'abc' }],
  ])('adds the comparison that %s does not have, marked, after the others', (kind, condition) => {
    expect(shownChoices(kind, condition)).toEqual([
      ...comparisonChoices(kind),
      { key: 'equals', label: 'docTypeRules_showWhenEquals', comparison: 'equals', missing: true },
    ]);
  });

  it('adds nothing while no comparison is chosen', () => {
    expect(shownChoices('list', { trigger: 'a' })).toEqual(comparisonChoices('list'));
  });
});

describe('fitToTrigger', () => {
  const chosen = { trigger: 'b', comparison: 'contains', value: 'red', kind: 'list' } as const;
  const items = (...value: string[]) => [{ alias: 'items', value }];

  it('keeps the value when the options of the new trigger have it', () => {
    expect(fitToTrigger(chosen, 'list', items('blue', 'red'))).toEqual(chosen);
  });

  it('clears the value when they do not, and keeps the comparison', () => {
    const fitted = fitToTrigger(chosen, 'list', items('blue'));

    expect(fitted).toMatchObject({ trigger: 'b', comparison: 'contains', kind: 'list' });
    expect(fitted.value).toBeUndefined();
  });

  it('keeps the value for a list without options, as for tags', () => {
    expect(fitToTrigger(chosen, 'list', [])).toEqual(chosen);
  });

  it('leaves the options of a text trigger out of it', () => {
    const text = { ...chosen, comparison: 'equals', kind: 'text' } as const;

    expect(fitToTrigger(text, 'text', items('blue'))).toEqual(text);
  });

  it('drops the comparison and the value for another kind', () => {
    expect(fitToTrigger(chosen, 'text', items('red'))).toEqual({ trigger: 'b', kind: 'text' });
  });
});

describe('incompleteHint', () => {
  const stored: StoredCondition = { trigger: 'a', comparison: 'equals', value: 'abc' };
  const draft = { ...stored, kind: 'text' } as const;
  const keepsOld = 'docTypeRules_showWhenIncomplete';
  const nothingSet = 'docTypeRules_showWhenIncompleteNew';

  it('is not there for a complete condition', () => {
    expect(incompleteHint(draft, stored, 'text')).toBeUndefined();
    expect(incompleteHint({ ...draft, value: 'new' }, stored, 'text')).toBeUndefined();
    expect(incompleteHint(draft, undefined, 'text')).toBeUndefined();
  });

  it('is not there for a stored rule that was not touched, also when it no longer fits or its trigger is gone', () => {
    expect(incompleteHint(stored, stored, undefined)).toBeUndefined();
    expect(incompleteHint({ ...stored, kind: 'list' }, stored, 'list')).toBeUndefined();
  });

  it('is not there when nothing is chosen', () => {
    expect(incompleteHint(undefined, undefined, undefined)).toBeUndefined();
  });

  it('is there for a trigger without a comparison', () => {
    expect(incompleteHint({ trigger: 'b', kind: 'number' }, undefined, 'number')).toBe(nothingSet);
    expect(incompleteHint({ trigger: 'b', kind: 'number' }, stored, 'number')).toBe(keepsOld);
  });

  it('is there when the value of a stored rule is cleared', () => {
    expect(incompleteHint({ ...draft, value: '' }, stored, 'text')).toBe(keepsOld);
  });

  it('is there while the kind of a new trigger is not known, because nothing is written yet', () => {
    expect(incompleteHint({ ...draft, trigger: 'b' }, stored, undefined)).toBe(keepsOld);
  });
});

describe('isStale', () => {
  const stored: StoredCondition = { trigger: 'a', comparison: 'equals', value: 'abc' };

  it('is true for a stored rule that the kind of its trigger has no comparison for', () => {
    expect(isStale(stored, stored, 'list')).toBe(true);
    expect(isStale({ ...stored, kind: 'boolean' }, stored, 'boolean')).toBe(true);
  });

  it('is true when only the value no longer fits', () => {
    expect(isStale(stored, stored, 'number')).toBe(true);
  });

  it('is false for a rule that fits, while the kind is not known and without a rule', () => {
    expect(isStale(stored, stored, 'text')).toBe(false);
    expect(isStale(stored, stored, undefined)).toBe(false);
    expect(isStale(undefined, undefined, 'list')).toBe(false);
  });

  it('is false once the rule is edited: then it is complete, or the other hint is there', () => {
    const edited = { trigger: 'a', kind: 'list', comparison: 'contains' } as const;

    expect(isStale(edited, stored, 'list')).toBe(false);
    expect(incompleteHint(edited, stored, 'list')).toBeDefined();
  });
});

// Checked by `tsc` in `npm run build`, not by the test run.
describe('the hand-written type', () => {
  it('is the one of the API', () => {
    expectTypeOf<StoredCondition>().toEqualTypeOf<RuleConditionModel>();
  });
});
