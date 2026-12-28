import { describe, expect, expectTypeOf, it } from 'vitest';
import type * as api from '../api/types.gen.js';
import { comparisonsOf, needsValue, triggerKindOf, type ConditionComparison, type TriggerKind } from './trigger-kinds.js';

describe('triggerKindOf', () => {
    it.each<[string | undefined, TriggerKind]>([
        ['Umbraco.TrueFalse', 'boolean'],
        ['Umbraco.TextBox', 'text'],
        ['Umbraco.TextArea', 'text'],
        ['Umbraco.RadioButtonList', 'text'],
        ['Umbraco.EmailAddress', 'text'],
        ['Umbraco.Integer', 'number'],
        ['Umbraco.Decimal', 'number'],
        ['Umbraco.DropDown.Flexible', 'list'],
        ['Umbraco.CheckBoxList', 'list'],
        ['Umbraco.Tags', 'list'],
        ['Umbraco.ContentPicker', 'other'],
        ['umbraco.textbox', 'other'],
        [undefined, 'other'],
    ])('the kind of %s is %s', (alias, expected) => {
        expect(triggerKindOf(alias)).toBe(expected);
    });
});

describe('comparisonsOf', () => {
    it.each<[TriggerKind, ConditionComparison[]]>([
        ['boolean', ['equals']],
        ['text', ['equals', 'notEquals', 'isEmpty', 'isNotEmpty']],
        ['number', ['equals', 'notEquals', 'isEmpty', 'isNotEmpty']],
        ['list', ['contains', 'notContains', 'isEmpty', 'isNotEmpty']],
        ['other', ['isEmpty', 'isNotEmpty']],
    ])('%s has its comparisons', (kind, expected) => {
        expect(comparisonsOf(kind)).toEqual(expected);
    });

    it('gives a list of its own to every caller', () => {
        comparisonsOf('boolean').push('notEquals');

        expect(comparisonsOf('boolean')).toEqual(['equals']);
    });
});

describe('needsValue', () => {
    it.each<[ConditionComparison, boolean]>([
        ['equals', true],
        ['notEquals', true],
        ['contains', true],
        ['notContains', true],
        ['isEmpty', false],
        ['isNotEmpty', false],
    ])('%s needs a value: %s', (comparison, expected) => {
        expect(needsValue(comparison)).toBe(expected);
    });
});

// Checked by `tsc` in `npm run build`, not by the test run.
describe('the hand-written types', () => {
    it('are the ones of the API', () => {
        expectTypeOf<TriggerKind>().toEqualTypeOf<api.TriggerKind>();
        expectTypeOf<ConditionComparison>().toEqualTypeOf<api.ConditionComparison>();
    });
});
