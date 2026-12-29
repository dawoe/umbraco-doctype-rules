import { parseNumber } from './condition-evaluator.js';
import { comparisonsOf, needsValue, type ConditionComparison, type TriggerKind } from './trigger-kinds.js';

/** The members of a property's rules that hold a condition. */
export type ConditionMember = 'showWhen' | 'mandatoryWhen';

/** A condition as the rules of a property store it. */
export type StoredCondition = { trigger: string; comparison: ConditionComparison; value?: string | null };

/** A property as far as it can be a trigger. */
export type TriggerProperty = {
  unique: string;
  alias: string;
  name: string;
  variesByCulture: boolean;
  variesBySegment: boolean;
  dataTypeUnique?: string;
};

type Variation = Pick<TriggerProperty, 'variesByCulture' | 'variesBySegment'>;

/** One entry of "Is"; the label is a localization key. `missing` marks a comparison the trigger does not have. */
export type ComparisonChoice = {
  key: string;
  label: string;
  comparison: ConditionComparison;
  value?: string;
  missing?: true;
};

export type ValueInput = 'none' | 'text' | 'number' | 'options';

export type TriggerOption = { value: string; label: string; missing?: true };

/** A condition while it is edited. */
export type ConditionDraft = {
  trigger: string;
  comparison?: ConditionComparison;
  value?: string | null;
  /** The kind of trigger the comparison and the value were chosen for; absent while it is not known. */
  kind?: TriggerKind;
};

const labels: Record<ConditionComparison, string> = {
  equals: 'docTypeRules_showWhenEquals',
  notEquals: 'docTypeRules_showWhenNotEquals',
  contains: 'docTypeRules_showWhenContains',
  notContains: 'docTypeRules_showWhenNotContains',
  isEmpty: 'docTypeRules_showWhenIsEmpty',
  isNotEmpty: 'docTypeRules_showWhenIsNotEmpty',
};

/** The condition a member of the rules of a property holds: the package stores one, in a list. */
export function readCondition(section: Record<string, unknown>, member: ConditionMember): StoredCondition | undefined {
  const conditions = section[member];
  const first: unknown = Array.isArray(conditions) ? conditions[0] : undefined;
  const { trigger, comparison, value } = (first ?? {}) as Record<string, unknown>;

  if (typeof trigger !== 'string' || !trigger || typeof comparison !== 'string' || !Object.hasOwn(labels, comparison)) {
    return undefined;
  }

  return { trigger, comparison: comparison as ConditionComparison, ...(typeof value === 'string' && { value }) };
}

// Without a condition the member is `undefined`, so it is removed and an empty section is not stored.
export function writeCondition(
  member: ConditionMember,
  condition: StoredCondition | undefined,
): Record<string, StoredCondition[] | undefined> {
  return { [member]: condition && [condition] };
}

export function readShowWhen(section: Record<string, unknown>): StoredCondition | undefined {
  return readCondition(section, 'showWhen');
}

export function writeShowWhen(condition: StoredCondition | undefined): Record<string, StoredCondition[] | undefined> {
  return writeCondition('showWhen', condition);
}

/** How a property varies on a document type: like the server, only as far as the type itself does. */
export function variationOn(type: Variation | undefined, property: Variation): Variation {
  return {
    variesByCulture: !!type?.variesByCulture && property.variesByCulture,
    variesBySegment: !!type?.variesBySegment && property.variesBySegment,
  };
}

/** The properties of a document type and its compositions. */
export function triggerProperties(
  contentTypes: Array<{
    properties: Array<Omit<TriggerProperty, 'dataTypeUnique'> & { dataType?: { unique: string } }>;
  }>,
  owner: Variation | undefined,
): TriggerProperty[] {
  return contentTypes
    .flatMap((contentType) => contentType.properties)
    .map((property) => ({
      unique: property.unique,
      alias: property.alias,
      name: property.name,
      ...variationOn(owner, property),
      dataTypeUnique: property.dataType?.unique,
    }));
}

/** The properties that a condition on this property can look at: those with a single value for each value it has. */
export function triggerCandidates(
  property: Pick<TriggerProperty, 'unique' | 'variesByCulture' | 'variesBySegment'>,
  all: TriggerProperty[],
): TriggerProperty[] {
  if (property.variesBySegment) {
    return [];
  }

  return all.filter(
    (candidate) =>
      candidate.unique !== property.unique &&
      !candidate.variesBySegment &&
      (property.variesByCulture || !candidate.variesByCulture),
  );
}

/** What "Is" offers for a trigger of this kind. A toggle has no value of its own to fill in: it is on or off. */
export function comparisonChoices(kind: TriggerKind): ComparisonChoice[] {
  if (kind === 'boolean') {
    return [
      { key: 'on', label: 'docTypeRules_showWhenOn', comparison: 'equals', value: 'true' },
      { key: 'off', label: 'docTypeRules_showWhenOff', comparison: 'equals', value: 'false' },
    ];
  }

  return comparisonsOf(kind).map((comparison) => ({ key: comparison, label: labels[comparison], comparison }));
}

/**
 * What "Is" shows. Without a known kind that is only the comparison the condition has, to be shown and not changed. A
 * comparison the kind does not have is added and marked: without it, another one would look chosen.
 */
export function shownChoices(kind: TriggerKind | undefined, draft: ConditionDraft): ComparisonChoice[] {
  const { comparison } = draft;
  const own = comparison ? [{ key: comparison, label: labels[comparison], comparison }] : [];

  if (!kind) {
    return own;
  }

  const choices = comparisonChoices(kind);
  return choiceOf(kind, draft) ? choices : [...choices, ...own.map((choice) => ({ ...choice, missing: true as const }))];
}

/** The choice a condition stands for; `undefined` when the kind has none for it. */
export function choiceOf(kind: TriggerKind, condition: ConditionDraft | undefined): ComparisonChoice | undefined {
  return comparisonChoices(kind).find(
    (choice) =>
      choice.comparison === condition?.comparison && (choice.value === undefined || choice.value === condition.value),
  );
}

/** What "Value" is for a comparison. */
export function valueInputOf(kind: TriggerKind, comparison: ConditionComparison): ValueInput {
  if (!needsValue(comparison)) {
    return 'none';
  }

  switch (kind) {
    case 'text':
    case 'number':
      return kind;
    case 'list':
      return 'options';
    default:
      return 'none';
  }
}

/**
 * The options in the values of a data type, with the stored one marked when it is no longer among them. Empty when the
 * data type has no options, as for tags: any text is possible then.
 */
export function optionsOf(
  dataTypeValues: Array<{ alias: string; value?: unknown }> | undefined,
  stored?: string | null,
): TriggerOption[] {
  const items = dataTypeValues?.find(({ alias }) => alias === 'items')?.value;
  const options = Array.isArray(items) ? items.flatMap(toOption) : [];

  return options.length && stored && !options.some(({ value }) => value === stored)
    ? [...options, { value: stored, label: stored, missing: true }]
    : options;
}

function toOption(item: unknown): TriggerOption[] {
  const { name, value } = (typeof item === 'string' ? { name: item, value: item } : (item ?? {})) as Record<string, unknown>;

  return typeof value === 'string' && value ? [{ value, label: typeof name === 'string' && name ? name : value }] : [];
}

/** Another trigger. Whether the comparison and the value stay is decided by `fitToTrigger`, when its kind is known. */
export function chooseTrigger(draft: ConditionDraft | undefined, trigger: string): ConditionDraft {
  return draft?.kind ? { ...draft, trigger } : { trigger };
}

/** The draft with the kind of its trigger. A comparison and value that were chosen for another kind are dropped. */
export function fitToKind(draft: ConditionDraft, kind: TriggerKind): ConditionDraft {
  return draft.kind && draft.kind !== kind ? { trigger: draft.trigger, kind } : { ...draft, kind };
}

/** The draft after another trigger was chosen. Of the same kind, it also loses an option the new trigger does not have. */
export function fitToTrigger(
  draft: ConditionDraft,
  kind: TriggerKind,
  dataTypeValues: Array<{ alias: string; value?: unknown }> | undefined,
): ConditionDraft {
  const fitted = fitToKind(draft, kind);
  const gone = kind === 'list' && optionsOf(dataTypeValues, fitted.value).some(({ missing }) => missing);

  return gone ? { ...fitted, value: undefined } : fitted;
}

/** Another comparison; the value stays when this one needs a value too. */
export function chooseComparison(draft: ConditionDraft, { comparison, value }: ComparisonChoice): ConditionDraft {
  return { ...draft, comparison, value: value ?? (needsValue(comparison) ? draft.value : undefined) };
}

/** The condition to store, or `undefined` while something is missing or the server would refuse it. */
export function completeCondition(draft: ConditionDraft | undefined): StoredCondition | undefined {
  if (!draft?.kind || !draft.comparison || !choiceOf(draft.kind, draft)) {
    return undefined;
  }

  const { trigger, comparison, value, kind } = draft;

  // The server refuses a value, also an empty one, with a comparison that takes none.
  if (!needsValue(comparison)) {
    return { trigger, comparison };
  }

  if (!value?.trim() || (kind === 'number' && parseNumber(value) === null)) {
    return undefined;
  }

  return { trigger, comparison, value };
}

/**
 * The localization key of the hint that what the box shows is not what the rules have; `undefined` when they agree or
 * the condition is complete, because a complete one is written at once. `kind` is that of the trigger in the draft,
 * `undefined` while it is not known.
 */
export function incompleteHint(
  draft: ConditionDraft | undefined,
  stored: StoredCondition | undefined,
  kind: TriggerKind | undefined,
): string | undefined {
  const complete = !!kind && draft?.kind === kind && !!completeCondition(draft);

  if (!draft || complete || isSame(draft, stored)) {
    return undefined;
  }

  return stored ? 'docTypeRules_showWhenIncomplete' : 'docTypeRules_showWhenIncompleteNew';
}

/**
 * Whether the stored rule, not touched yet, no longer fits its trigger: the server ignores it and refuses to save it
 * again. `kind` is that of the trigger, `undefined` while it is not known.
 */
export function isStale(
  draft: ConditionDraft | undefined,
  stored: StoredCondition | undefined,
  kind: TriggerKind | undefined,
): boolean {
  return !!draft && !!kind && isSame(draft, stored) && !completeCondition({ ...draft, kind });
}

function isSame(draft: ConditionDraft, stored: StoredCondition | undefined): boolean {
  return (
    draft.trigger === stored?.trigger &&
    draft.comparison === stored.comparison &&
    (draft.value ?? '') === (stored.value ?? '')
  );
}
