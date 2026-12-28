// The client's copy of the server's ConditionEvaluator. Both run the cases of condition-cases.json, so a change starts
// with a case there. Two things are not pinned by those cases and may differ from the server:
// - numbers beyond what a double holds exactly (2^53, or as many digits as that);
// - list entries that are objects.

import { comparisonsOf, type ConditionComparison, type TriggerKind } from './trigger-kinds.js';

// What the server's number parser takes.
const numberSyntax = /^\s*[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?\s*$/;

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
        return numberSyntax.test(text) && numberSyntax.test(expected) && Number(text) === Number(expected);
    }

    return foldCase(text.trim()) === foldCase(expected.trim());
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
    const entries = typeof raw === 'string' ? splitOptions(raw) : Array.isArray(raw) ? raw : [raw];

    return entries
        .map(entryText)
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
