import { UmbContextToken } from '@umbraco-cms/backoffice/context-api';
import type { DocTypeRulesProtectionRulesContext } from './protection-rules.context.js';

/** The rules of document types for what runs outside a document workspace, like the actions in a tree menu. */
export const UMB_DOCTYPE_PROTECTION_RULES_CONTEXT = new UmbContextToken<DocTypeRulesProtectionRulesContext>(
  'DocTypeRules.ProtectionRulesContext',
);
