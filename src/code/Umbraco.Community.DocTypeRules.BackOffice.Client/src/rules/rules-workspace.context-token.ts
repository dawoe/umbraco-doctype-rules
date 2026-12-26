import { UmbContextToken } from '@umbraco-cms/backoffice/context-api';
import type { DocTypeRulesWorkspaceContext } from './rules-workspace.context.js';

/** The rules of the document type that is open in the surrounding workspace. */
export const UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT = new UmbContextToken<DocTypeRulesWorkspaceContext>('DocTypeRules.WorkspaceContext');
