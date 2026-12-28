import type { RuleSection } from './rules-draft.js';

/** Property keys that a feature stores inside the rules of a property. */
export interface PropertyKeyReference {
  /** The property keys the rules of one property hold. */
  read(section: RuleSection): string[];
  /** The rules with every key that is in the map (old key → new key) replaced. */
  rewrite(section: RuleSection, map: ReadonlyMap<string, string>): RuleSection;
}

/** Without its line here, a stored key no longer matches when the server gives that property another key. */
export const propertyKeyReferences: PropertyKeyReference[] = [];
