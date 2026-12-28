import type { ConditionMember } from '../conditions/condition-control.js';
import type { RuleSection } from './rules-draft.js';

/** Property keys that a feature stores inside the rules of a property. */
export interface PropertyKeyReference {
  /** The property keys the rules of one property hold. */
  read(section: RuleSection): string[];
  /** The rules with every key that is in the map (old key → new key) replaced. */
  rewrite(section: RuleSection, map: ReadonlyMap<string, string>): RuleSection;
  /**
   * The rules without what points at one of these keys, for a rule that ends when that property is deleted. Leaves the
   * given section alone. Without this member the rule stays.
   */
  remove?(section: RuleSection, keys: ReadonlySet<string>): RuleSection;
}

/** Without its line here, a stored key no longer matches when the server gives that property another key. */
export const propertyKeyReferences: PropertyKeyReference[] = [
  conditionKeyReference('showWhen'),
  conditionKeyReference('mandatoryWhen'),
];

/** The triggers of the conditions a member holds. */
function conditionKeyReference(member: ConditionMember): PropertyKeyReference {
  return {
    read: ({ [member]: conditions }) =>
      Array.isArray(conditions) ? conditions.map(triggerOf).filter((key) => key !== undefined) : [],
    rewrite: (section, map) => {
      const conditions = section[member];

      if (!Array.isArray(conditions) || !conditions.some((item) => map.has(triggerOf(item) ?? ''))) {
        return section;
      }

      return {
        ...section,
        [member]: conditions.map((item) => {
          const trigger = map.get(triggerOf(item) ?? '');
          return trigger === undefined ? item : { ...item, trigger };
        }),
      };
    },
    // As the server does when it saves the document type.
    remove: (section, keys) => {
      const { [member]: conditions, ...others } = section;

      if (!Array.isArray(conditions) || !conditions.some((item) => keys.has(triggerOf(item) ?? ''))) {
        return section;
      }

      const kept = conditions.filter((item) => !keys.has(triggerOf(item) ?? ''));
      return kept.length ? { ...section, [member]: kept } : others;
    },
  };
}

function triggerOf(item: unknown): string | undefined {
  const trigger = (item as { trigger?: unknown } | null | undefined)?.trigger;

  return typeof trigger === 'string' ? trigger : undefined;
}
