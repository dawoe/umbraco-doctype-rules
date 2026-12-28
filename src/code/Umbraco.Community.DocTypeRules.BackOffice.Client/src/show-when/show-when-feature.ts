import type { Observable } from '@umbraco-cms/backoffice/observable-api';
import type { EffectiveConditionModel } from '../api/index.js';
import { evaluateCondition } from '../conditions/condition-evaluator.js';
import type { EffectiveRulesTarget } from '../effective/effective-rules-target.js';
import type { PropertyRuleApplier, PropertyRuleDecision } from '../effective/property-rule-applier.js';
import type { EffectiveRules } from '../rules/types.js';

export const SHOW_WHEN_FEATURE = 'ShowWhen';

/** What the feature needs of a target; `EffectiveRulesTarget` has it. */
export type ShowWhenTarget = Pick<EffectiveRulesTarget, 'part' | 'getValue' | 'observeValue'> & {
  applier: Pick<PropertyRuleApplier, 'set'>;
};

type Subscription = { unsubscribe(): void };
type ConditionalProperty = { propertyKey: string; conditions: EffectiveConditionModel[] };

/** Hides the properties whose conditions do not hold, and follows the values the conditions look at. */
export class ShowWhenFeature {
  #cultures: Observable<readonly string[]>;
  /** What ends following the values, per target. */
  #stops = new Map<ShowWhenTarget, () => void>();

  /**
   * `cultures`: for a page every language it can have; for a block the one language it is on, or none when it is
   * invariant. It must emit at once.
   */
  constructor(cultures: Observable<readonly string[]>) {
    this.#cultures = cultures;
  }

  /** The `onApply` callback. The first decisions are made before it returns: the properties show right after it. */
  apply(rules: EffectiveRules | undefined, target: ShowWhenTarget): void {
    this.#stops.get(target)?.();
    this.#stops.delete(target);

    const properties = conditionalProperties(rules);

    if (properties.length === 0) {
      target.applier.set(SHOW_WHEN_FEATURE, []);
      return;
    }

    this.#stops.set(target, follow(properties, target, this.#cultures));
  }

  /** Ends following the values. The decisions stay: they go with the guards, which may be gone already. */
  destroy(): void {
    this.#stops.forEach((stop) => stop());
    this.#stops.clear();
  }
}

function conditionalProperties(rules: EffectiveRules | undefined): ConditionalProperty[] {
  return Object.entries(rules?.properties ?? {}).flatMap(([propertyKey, { showWhen }]) =>
    showWhen?.length ? [{ propertyKey, conditions: showWhen }] : [],
  );
}

/** Sets the decisions now and on every change of a language or a trigger. Returns what ends it. */
function follow(
  properties: ConditionalProperty[],
  target: ShowWhenTarget,
  cultures: Observable<readonly string[]>,
): () => void {
  let values: Subscription[] = [];
  const stopValues = () => values.forEach((subscription) => subscription.unsubscribe());

  const languages = cultures.subscribe((current) => {
    const decide = () => target.applier.set(SHOW_WHEN_FEATURE, decisionsOf(properties, target, current));
    // Every subscription emits at once; one decision after all of them is enough.
    let subscribing = true;

    stopValues();
    values = triggersOf(properties, target, current).map(({ alias, culture }) =>
      target.observeValue(alias, culture).subscribe(() => {
        if (!subscribing) {
          decide();
        }
      }),
    );
    subscribing = false;
    decide();
  });

  return () => {
    languages.unsubscribe();
    stopValues();
  };
}

/** The values to follow, each once. */
function triggersOf(properties: ConditionalProperty[], target: ShowWhenTarget, cultures: readonly string[]) {
  const triggers = properties.flatMap(({ conditions }) =>
    conditions.flatMap((condition) =>
      scopesOf(conditions, target, cultures).map((scope) => ({
        alias: condition.triggerAlias,
        culture: triggerCulture(condition, target, cultures, scope),
      })),
    ),
  );

  return [...new Map(triggers.map((trigger) => [JSON.stringify([trigger.alias, trigger.culture]), trigger])).values()];
}

function decisionsOf(
  properties: ConditionalProperty[],
  target: ShowWhenTarget,
  cultures: readonly string[],
): PropertyRuleDecision[] {
  return properties.flatMap(({ propertyKey, conditions }) =>
    scopesOf(conditions, target, cultures)
      .filter((scope) => !conditions.every((condition) => holds(condition, target, cultures, scope)))
      .map((culture) => ({ propertyKey, ...(culture === undefined ? {} : { culture }), view: false as const })),
  );
}

/** What there is a decision for: each language of a page when the property varies, otherwise the property as a whole. */
function scopesOf(
  conditions: EffectiveConditionModel[],
  target: ShowWhenTarget,
  cultures: readonly string[],
): ReadonlyArray<string | undefined> {
  return target.part === 'document' && conditions.some((condition) => condition.variesByCulture)
    ? cultures
    : [undefined];
}

function holds(
  condition: EffectiveConditionModel,
  target: ShowWhenTarget,
  cultures: readonly string[],
  scope: string | undefined,
): boolean {
  const value = target.getValue(condition.triggerAlias, triggerCulture(condition, target, cultures, scope));

  return evaluateCondition(condition.kind, value, condition.comparison, condition.value);
}

/** The language to read the trigger in; `null` for the invariant value. */
function triggerCulture(
  condition: EffectiveConditionModel,
  target: ShowWhenTarget,
  cultures: readonly string[],
  scope: string | undefined,
): string | null {
  if (!condition.triggerVariesByCulture) {
    return null;
  }

  return (target.part === 'document' ? scope : cultures[0]) ?? null;
}
