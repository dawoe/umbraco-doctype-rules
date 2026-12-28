import { describe, expect, it } from 'vitest';
// The table the server's decision runs too; as text, so that the type check does not need Node's types.
import table from '../../../../test/mandatory-cases.json?raw';
import { isEmptyValue, isMandatory, type MandatoryRules } from './mandatory.js';

interface SharedCase extends MandatoryRules {
    name: string;
    values: Array<{ alias: string; culture?: string; browser: unknown; stored: unknown }>;
    culture: string | null;
    expected: boolean;
}

const cases: SharedCase[] = JSON.parse(table);

const shapes = cases.flatMap((item) => (['browser', 'stored'] as const).map((shape) => ({ ...item, shape })));

describe('isMandatory', () => {
    it.each(shapes)('$name ($shape)', ({ values, shape, culture, expected, ...rules }) => {
        const read = (alias: string, language: string | null) =>
            values.find((entry) => entry.alias === alias && (entry.culture ?? null) === language)?.[shape];

        expect(isMandatory(rules, culture, read)).toBe(expected);
    });
});

describe('isEmptyValue', () => {
    it.each([null, undefined, '', '  ', [], {}, { contentData: [], layout: {} }])('%j is empty', (value) => {
        expect(isEmptyValue(value)).toBe(true);
    });

    it.each([0, false, 'x', [1]])('%j is not empty', (value) => {
        expect(isEmptyValue(value)).toBe(false);
    });
});
