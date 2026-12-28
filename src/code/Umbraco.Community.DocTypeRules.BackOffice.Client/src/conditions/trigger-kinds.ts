// The client's copy of the server's TriggerKinds and ConditionComparison.

export type TriggerKind = 'boolean' | 'text' | 'number' | 'list' | 'other';

export type ConditionComparison = 'equals' | 'notEquals' | 'contains' | 'notContains' | 'isEmpty' | 'isNotEmpty';

const comparisons: Record<TriggerKind, readonly ConditionComparison[]> = {
    boolean: ['equals'],
    text: ['equals', 'notEquals', 'isEmpty', 'isNotEmpty'],
    number: ['equals', 'notEquals', 'isEmpty', 'isNotEmpty'],
    list: ['contains', 'notContains', 'isEmpty', 'isNotEmpty'],
    other: ['isEmpty', 'isNotEmpty'],
};

/** The kind of a trigger with this property editor; `other` for an editor that is not known. */
export function triggerKindOf(propertyEditorSchemaAlias: string | undefined): TriggerKind {
    switch (propertyEditorSchemaAlias) {
        case 'Umbraco.TrueFalse':
            return 'boolean';
        case 'Umbraco.TextBox':
        case 'Umbraco.TextArea':
        case 'Umbraco.RadioButtonList':
        case 'Umbraco.EmailAddress':
            return 'text';
        case 'Umbraco.Integer':
        case 'Umbraco.Decimal':
            return 'number';
        case 'Umbraco.DropDown.Flexible':
        case 'Umbraco.CheckBoxList':
        case 'Umbraco.Tags':
            return 'list';
        default:
            return 'other';
    }
}

/** The comparisons a trigger of this kind allows. */
export function comparisonsOf(kind: TriggerKind): ConditionComparison[] {
    return [...comparisons[kind]];
}

/** False for the comparisons about emptiness, which compare with nothing. */
export function needsValue(comparison: ConditionComparison): boolean {
    return comparison !== 'isEmpty' && comparison !== 'isNotEmpty';
}
