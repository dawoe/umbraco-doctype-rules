import { UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document-type';
import type { UmbConditionConfigBase, UmbConditionControllerArguments } from '@umbraco-cms/backoffice/extension-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UmbConditionBase } from '@umbraco-cms/backoffice/extension-registry';
import { observeOwnerIsElement } from '../owner-element-type.js';

export type NotElementTypeConditionConfig = UmbConditionConfigBase<'DocTypeRules.Condition.NotElementType'>;

/**
 * Permitted from the moment the surrounding document type is known not to be an element type, and from then on. Umbraco
 * 17 cannot take a workspace view away: `UmbWorkspaceEditorContext` destroys it but keeps it in its list, so the tab
 * stays and no longer works, also when the condition turns true again. The view shows a text for element types instead.
 * Because it cannot be taken back, only an answer about the document type the workspace is on counts.
 */
export class NotElementTypeCondition extends UmbConditionBase<NotElementTypeConditionConfig> {
  constructor(host: UmbControllerHost, args: UmbConditionControllerArguments<NotElementTypeConditionConfig>) {
    super(host, args);

    this.consumeContext(UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT, (workspace) => {
      this.observe(
        workspace && observeOwnerIsElement(workspace),
        (isElement) => {
          if (isElement === false) {
            this.permitted = true;
          }
        },
        'observeIsElement',
      );
    });
  }
}

export { NotElementTypeCondition as api };

declare global {
  interface UmbExtensionConditionConfigMap {
    docTypeRulesNotElementType: NotElementTypeConditionConfig;
  }
}
