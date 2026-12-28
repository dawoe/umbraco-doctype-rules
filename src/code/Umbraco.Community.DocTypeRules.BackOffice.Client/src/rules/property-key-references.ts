import type { RuleSection } from './rules-draft.js';

/** Property keys that a feature stores inside the rules of a property. */
export interface PropertyKeyReference {
  /** The property keys the rules of one property hold. */
  read(section: RuleSection): string[];
  /** The rules with every key that is in the map (old key → new key) replaced. */
  rewrite(section: RuleSection, map: ReadonlyMap<string, string>): RuleSection;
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
  },
];

function triggerOf(item: unknown): string | undefined {
  const trigger = (item as { trigger?: unknown } | null | undefined)?.trigger;

  return typeof trigger === 'string' ? trigger : undefined;
}
