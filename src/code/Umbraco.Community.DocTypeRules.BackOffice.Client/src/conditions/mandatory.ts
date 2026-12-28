// The client's copy of the server's ConditionalMandatory. Both run the cases of mandatory-cases.json, so a change starts
// with a case there.

import type { EffectiveConditionModel } from '../api/index.js';
import { evaluateCondition } from './condition-evaluator.js';

export type MandatoryRules = {
    mandatoryWhen?: EffectiveConditionModel[] | null;
    showWhen?: EffectiveConditionModel[] | null;
};

/**
 * Answers whether the rules make a property mandatory: its mandatory conditions hold, and so do the conditions that
 * show it, because a hidden property is never mandatory.
 *
 * `culture` is the language the property is judged in, `null` for an invariant property. `read` gives the value of a
 * sibling; a `null` language is the invariant value.
 */
export function isMandatory(
    rules: MandatoryRules,
    culture: string | null,
    read: (alias: string, culture: string | null) => unknown,
): boolean {
    const holds = (condition: EffectiveConditionModel) =>
        evaluateCondition(
            condition.kind,
            read(condition.triggerAlias, condition.triggerVariesByCulture ? culture : null),
            condition.comparison,
            condition.value,
        );

    return !!rules.mandatoryWhen?.length && rules.mandatoryWhen.every(holds) && (rules.showWhen?.every(holds) ?? true);
}

/**
 * What the browser calls empty for a property it has no editor for: the evaluator's "is empty" of kind `other`, and two
 * values the server refuses for a mandatory property but the evaluator, which conditional display shares, does not call
 * empty: a list of only blank texts (the tags editor leaves `[""]`) and a rich text without markup.
 */
export function isEmptyValue(value: unknown): boolean {
    return (
        evaluateCondition('other', value, 'isEmpty') ||
        (Array.isArray(value) && value.every((entry) => typeof entry === 'string' && isBlank(entry))) ||
        isRichTextWithoutMarkup(value)
    );
}

function isRichTextWithoutMarkup(value: unknown): boolean {
    if (typeof value !== 'object' || value === null || !Object.hasOwn(value, 'markup')) {
        return false;
    }

    return isBlank((value as { markup: unknown }).markup);
}

function isBlank(value: unknown): boolean {
    return value === null || value === undefined || (typeof value === 'string' && value.trim() === '');
}
