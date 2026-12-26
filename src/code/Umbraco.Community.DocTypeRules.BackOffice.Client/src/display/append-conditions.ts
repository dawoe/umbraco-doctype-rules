import type { DisplayRule } from './shown-by-rules.js';

/** Umbraco's extensions that a document type can take out of the content editor of its pages. */
export const HIDEABLE: Array<{ alias: string; rule: DisplayRule }> = [
  // The button draws its own menu, so the preview options go with it.
  { alias: 'Umb.WorkspaceAction.Document.SaveAndPreview', rule: 'preview' },
  { alias: 'Umb.WorkspaceInfoApp.Document.Links', rule: 'links' },
];

export const appendDisplayConditions = (registry: { appendCondition(alias: string, condition: unknown): void }): void => {
  // A new config object for each: Umbraco keys its condition controllers on it.
  HIDEABLE.forEach(({ alias, rule }) => registry.appendCondition(alias, { alias: 'DocTypeRules.Condition.NotHiddenByRules', rule }));
};
