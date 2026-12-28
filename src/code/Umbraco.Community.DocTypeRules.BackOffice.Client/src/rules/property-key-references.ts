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
  // The triggers of "show only when".
  {
    read: ({ showWhen }) => (Array.isArray(showWhen) ? showWhen.map(triggerOf).filter((key) => key !== undefined) : []),
    rewrite: (section, map) => {
      const { showWhen } = section;

      if (!Array.isArray(showWhen) || !showWhen.some((item) => map.has(triggerOf(item) ?? ''))) {
        return section;
      }

      return {
        ...section,
        showWhen: showWhen.map((item) => {
          const trigger = map.get(triggerOf(item) ?? '');
          return trigger === undefined ? item : { ...item, trigger };
        }),
      };
    },
    // As the server does when it saves the document type.
    remove: (section, keys) => {
      const { showWhen, ...others } = section;

      if (!Array.isArray(showWhen) || !showWhen.some((item) => keys.has(triggerOf(item) ?? ''))) {
        return section;
      }

      const kept = showWhen.filter((item) => !keys.has(triggerOf(item) ?? ''));
      return kept.length ? { ...section, showWhen: kept } : others;
    },
  },
];

function triggerOf(item: unknown): string | undefined {
  const trigger = (item as { trigger?: unknown } | null | undefined)?.trigger;

  return typeof trigger === 'string' ? trigger : undefined;
}
