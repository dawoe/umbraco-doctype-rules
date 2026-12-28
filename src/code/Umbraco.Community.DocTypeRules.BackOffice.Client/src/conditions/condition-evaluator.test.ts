import { describe, expect, it } from 'vitest';
// The table the server's evaluator runs too; as text, so that the type check does not need Node's types.
import table from '../../../../test/condition-cases.json?raw';
import { evaluateCondition } from './condition-evaluator.js';
import type { ConditionComparison, TriggerKind } from './trigger-kinds.js';

interface SharedCase {
    name: string;
    kind: TriggerKind;
    comparison: ConditionComparison;
    value?: string;
    browser: unknown;
    stored: unknown;
    expected: boolean;
}

const cases: SharedCase[] = JSON.parse(table);

const shapes = cases.flatMap((item) =>
    (['browser', 'stored'] as const).map((shape) => ({ ...item, shape, raw: item[shape] })),
);

describe('evaluateCondition', () => {
    it.each(shapes)('$name ($shape)', ({ kind, raw, comparison, value, expected }) => {
        expect(evaluateCondition(kind, raw, comparison, value)).toBe(expected);
    });

    it('reads no value at all as null', () => {
        expect(evaluateCondition('text', undefined, 'isEmpty')).toBe(true);
        expect(evaluateCondition('list', undefined, 'isEmpty')).toBe(true);
        expect(evaluateCondition('other', undefined, 'isEmpty')).toBe(true);
    });
});
