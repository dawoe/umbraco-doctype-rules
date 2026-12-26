import type { EffectiveRulesModel, RuleWarningModel } from '../api/index.js';

/**
 * The rules of one document type as the client holds them. Sections and members this version does not know are passed
 * along unchanged, so that saving a loaded set keeps them.
 */
export type RuleSet = {
  schemaVersion: number;
  document: Record<string, unknown>;
  properties: Record<string, Record<string, unknown>>;
  containers: Record<string, Record<string, unknown>>;
};

/** A new set without any rules, in the schema version the server writes. */
export const emptyRuleSet = (): RuleSet => ({ schemaVersion: 1, document: {}, properties: {}, containers: {} });

/** Something about the rules that needs attention; it does not block saving. */
export type RuleWarning = RuleWarningModel;

/** The rules that apply to content of one document type, including those of its compositions. */
export type EffectiveRules = EffectiveRulesModel;

/** The document types that have a protection rule, per rule. */
export type ProtectedTypes = { preventUnpublish: ReadonlySet<string>; preventDelete: ReadonlySet<string> };

export type LoadResult =
  | { kind: 'loaded'; rules: RuleSet; warnings: RuleWarning[] }
  | { kind: 'notFound' }
  | { kind: 'error'; message: string };

export type SaveResult =
  | { kind: 'saved'; rules: RuleSet; warnings: RuleWarning[] }
  | { kind: 'invalid'; message: string }
  | { kind: 'notFound' }
  | { kind: 'error'; message: string };
