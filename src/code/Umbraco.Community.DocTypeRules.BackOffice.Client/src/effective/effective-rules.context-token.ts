import { UmbContextToken } from '@umbraco-cms/backoffice/context-api';
import type { DocTypeRulesEffectiveRulesContext } from './effective-rules.context.js';

/** The effective rules of the document that is open in the surrounding workspace. */
export const UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT = new UmbContextToken<DocTypeRulesEffectiveRulesContext>(
  'DocTypeRules.EffectiveRulesContext',
);
