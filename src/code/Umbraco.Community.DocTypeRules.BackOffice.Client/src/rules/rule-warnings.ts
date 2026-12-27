import type { RuleWarning } from './types.js';

/** The warnings about one property. */
export function propertyWarnings(warnings: RuleWarning[], propertyUnique: string | undefined): RuleWarning[] {
  return propertyUnique ? warnings.filter((warning) => warning.propertyKey === propertyUnique) : [];
}

/** The warnings about the document type itself and about its tabs and groups, which have no settings of their own. */
export function documentWarnings(warnings: RuleWarning[]): RuleWarning[] {
  return warnings.filter((warning) => !warning.propertyKey);
}
