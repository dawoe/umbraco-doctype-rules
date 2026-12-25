import { UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document-type';
import type { UmbConditionConfigBase, UmbConditionControllerArguments } from '@umbraco-cms/backoffice/extension-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UmbConditionBase } from '@umbraco-cms/backoffice/extension-registry';

export type NotElementTypeConditionConfig = UmbConditionConfigBase<'DocTypeRules.Condition.NotElementType'>;

/**
 * Permitted while the surrounding document type is known not to be an element type. Umbraco 17 adds a workspace view
 * that becomes permitted, but does not take away one that stops being permitted (`UmbWorkspaceEditorContext`): after
 * switching "element type" on, the tab stays, without working, until the document type is opened again.
 */
export class NotElementTypeCondition extends UmbConditionBase<NotElementTypeConditionConfig> {
  constructor(host: UmbControllerHost, args: UmbConditionControllerArguments<NotElementTypeConditionConfig>) {
    super(host, args);

    this.consumeContext(UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT, (workspace) => {
      this.observe(workspace?.isElement, (isElement) => (this.permitted = isElement === false), 'observeIsElement');
    });
  }
}

export { NotElementTypeCondition as api };

declare global {
  interface UmbExtensionConditionConfigMap {
    docTypeRulesNotElementType: NotElementTypeConditionConfig;
  }
}
