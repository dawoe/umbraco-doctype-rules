import type { ProtectedAction } from './action-permitted.js';

/** Umbraco's actions that are not offered on a protected page. */
export const PROTECTED_ACTIONS: Array<{ alias: string; rule: ProtectedAction }> = [
  { alias: 'Umb.EntityAction.Document.Unpublish', rule: 'unpublish' },
  { alias: 'Umb.Document.WorkspaceActionMenuItem.Unpublish', rule: 'unpublish' },
  { alias: 'Umb.EntityAction.Document.RecycleBin.Trash', rule: 'trash' },
  { alias: 'Umb.EntityAction.Document.Delete', rule: 'delete' },
];

export const appendProtectionConditions = (registry: {
  appendCondition(alias: string, condition: unknown): void;
}): void => {
  // A new config object for each: Umbraco keys its condition controllers on it.
  PROTECTED_ACTIONS.forEach(({ alias, rule }) =>
    registry.appendCondition(alias, { alias: 'DocTypeRules.Condition.DocumentNotProtected', rule }),
  );
};
