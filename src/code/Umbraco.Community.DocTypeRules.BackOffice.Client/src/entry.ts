import type { UmbEntryPointOnInit } from '@umbraco-cms/backoffice/extension-api';
import { appendDisplayConditions } from './display/append-conditions.js';
import { registerForPropertyEditorUis } from './mandatory-when/property-editor-uis.js';
import { manifests } from './manifests.js';
import { appendProtectionConditions } from './protection/append-conditions.js';

export { UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT } from './effective/effective-rules.context-token.js';
export type { DocTypeRulesEffectiveRulesContext } from './effective/effective-rules.context.js';
export type { ApplyEffectiveRules } from './effective/current-document-rules.js';
export type { EffectiveRules } from './rules/types.js';
export type * from './rules/extension-types.js';

export const onInit: UmbEntryPointOnInit = (_host, extensionRegistry) => {
  extensionRegistry.registerMany(manifests);
  appendProtectionConditions(extensionRegistry);
  appendDisplayConditions(extensionRegistry);
  registerForPropertyEditorUis(extensionRegistry);
};
