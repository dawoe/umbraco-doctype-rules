// The client's copy of the server's ConditionEvaluator. Both run the cases of condition-cases.json, so a change starts
// with a case there. Known differences from the server, which no case pins:
// - numbers beyond what a double holds exactly (2^53, or as many digits as that);
// - list entries that are objects;
// - numbers below 1e-6 rendered as text ("1e-7" here, "0.0000001" there);
// - case folding of polytonic Greek.

import { comparisonsOf, type ConditionComparison, type TriggerKind } from './trigger-kinds.js';

// Just above the largest number the server's decimal holds.
const numberLimit = 2 ** 96;
// What the server's number parser takes: of the white space only tab to carriage return and the space.
const numberSyntax = /^[\t-\r ]*[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?[\t-\r ]*$/;

/**
 * Answers whether a condition holds for the value of its trigger; false for a comparison the kind does not allow.
 */
export function evaluateCondition(
    kind: TriggerKind,
    raw: unknown,
    comparison: ConditionComparison,
    value?: string | null,
): boolean {
    if (!comparisonsOf(kind).includes(comparison)) {
        return false;
    }

    const expected = value ?? '';

    switch (comparison) {
        case 'equals':
            return isEqual(kind, raw, expected);
        case 'notEquals':
            return !isEqual(kind, raw, expected);
        case 'contains':
            return hasOption(raw, expected);
        case 'notContains':
            return !hasOption(raw, expected);
        case 'isEmpty':
            return isEmpty(kind, raw);
        case 'isNotEmpty':
            return !isEmpty(kind, raw);
    }
}

function isEqual(kind: TriggerKind, raw: unknown, expected: string): boolean {
    if (kind === 'boolean') {
        // An empty toggle is off, so "is off" holds for no value at all.
        if (expected === 'true') {
            return isOn(raw);
        }

        return expected === 'false' && !isOn(raw);
    }

    if (isEmpty(kind, raw)) {
        return false;
    }

    const text = scalarText(raw);

    if (text === null) {
        return false;
    }

    if (kind === 'number') {
        const number = parseNumber(text);

        return number !== null && number === parseNumber(expected);
    }

    return foldCase(text.trim()) === foldCase(expected.trim());
}

/** The number the server reads in a text; null for what is not a number to it, or too large to be one. */
export function parseNumber(text: string): number | null {
    const number = numberSyntax.test(text) ? Number(text) : Number.NaN;

    return Math.abs(number) < numberLimit ? number : null;
}

function isOn(raw: unknown): boolean {
    const text = scalarText(raw);

    return text === '1' || text === 'true';
}

// The server's OrdinalIgnoreCase: one character for one character, so "ß" is not "SS". It also keeps the dotless i and
// the long s apart from "I" and "S".
function foldCase(text: string): string {
    return Array.from(text, (character) => {
        const upper = character.toUpperCase();

        return character === 'ı' || character === 'ſ' || upper.length !== character.length ? character : upper;
    }).join('');
}

// Null for what is not a single value.
function scalarText(raw: unknown): string | null {
    return typeof raw === 'string' || typeof raw === 'number' || typeof raw === 'boolean' ? String(raw) : null;
}

function hasOption(raw: unknown, expected: string): boolean {
    return options(raw).includes(expected.trim());
}

function options(raw: unknown): string[] {
    // An object that is the whole value has no options; only one that is an entry has a text.
    const entries =
        typeof raw === 'string'
            ? splitOptions(raw).map(entryText)
            : Array.isArray(raw)
              ? raw.map(entryText)
              : [scalarText(raw)];

    return entries
        .map((entry) => entry?.trim() ?? '')
        .filter((entry) => entry !== '');
}

function splitOptions(text: string): unknown[] {
    const json = text.trimStart().startsWith('[') ? parseJson(text) : undefined;

    return Array.isArray(json) ? json : text.split(',');
}

function entryText(entry: unknown): string | null {
    return typeof entry === 'object' && entry !== null ? JSON.stringify(entry) : scalarText(entry);
}

function isEmpty(kind: TriggerKind, raw: unknown): boolean {
    if (kind === 'list') {
        return options(raw).length === 0;
    }

    if (kind === 'other') {
        return isEmptyOther(raw);
    }

    return isBlank(raw);
}

function isBlank(raw: unknown): boolean {
    return raw === null || raw === undefined || (typeof raw === 'string' && raw.trim() === '');
}

function isEmptyOther(raw: unknown): boolean {
    if (isBlank(raw)) {
        return true;
    }

    if (typeof raw !== 'string') {
        return isEmptyJson(raw);
    }

    const start = raw.trimStart()[0];

    return (start === '{' || start === '[') && isEmptyJson(parseJson(raw));
}

// An array without items, an object without members, a block value without blocks or a date value without a date.
function isEmptyJson(json: unknown): boolean {
    if (Array.isArray(json)) {
        return json.length === 0;
    }

    if (typeof json !== 'object' || json === null) {
        return false;
    }

    const members = json as Record<string, unknown>;

    return (
        Object.keys(members).length === 0 ||
        (Array.isArray(members.contentData) && members.contentData.length === 0) ||
        (Object.hasOwn(members, 'date') && isBlank(members.date))
    );
}

// Undefined, which no JSON can hold, for a text that is not JSON.
function parseJson(text: string): unknown {
    try {
        return JSON.parse(text);
    } catch {
        return undefined;
    }
}
