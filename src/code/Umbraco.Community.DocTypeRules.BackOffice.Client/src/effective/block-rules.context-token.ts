import { UmbContextToken } from '@umbraco-cms/backoffice/context-api';
import type { DocTypeRulesBlockRulesContext } from './block-rules.context.js';

/** The effective rules of the element types of the block that is open in the surrounding workspace. */
export const UMB_DOCTYPE_BLOCK_RULES_CONTEXT = new UmbContextToken<DocTypeRulesBlockRulesContext>(
  'DocTypeRules.BlockRulesContext',
);
