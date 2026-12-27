import { UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document-type';
import type { UmbConditionConfigBase, UmbConditionControllerArguments } from '@umbraco-cms/backoffice/extension-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UmbConditionBase, umbExtensionsRegistry } from '@umbraco-cms/backoffice/extension-registry';
import { mergeObservables } from '@umbraco-cms/backoffice/observable-api';
import { observeHasElementTypeControls } from '../element-type-controls.js';
import { observeOwnerIsElement } from '../owner-element-type.js';

export type NotElementTypeConditionConfig = UmbConditionConfigBase<'DocTypeRules.Condition.NotElementType'>;

/**
 * Permitted from the moment the surrounding document type is known not to be an element type, or to be one while a
 * document control is for element types, and from then on. Umbraco 17 cannot take a workspace view away:
 * `UmbWorkspaceEditorContext` destroys it but keeps it in its list, so the tab stays and no longer works, also when the
 * condition turns true again. The view shows a text for element types without controls instead. Because it cannot be
 * taken back, only an answer about the document type the workspace is on counts.
 */
export class NotElementTypeCondition extends UmbConditionBase<NotElementTypeConditionConfig> {
  constructor(host: UmbControllerHost, args: UmbConditionControllerArguments<NotElementTypeConditionConfig>) {
    super(host, args);

    this.consumeContext(UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT, (workspace) => {
      this.observe(
        workspace &&
          mergeObservables(
            [observeOwnerIsElement(workspace), observeHasElementTypeControls(umbExtensionsRegistry)],
            ([isElement, hasControls]) => isElement === false || (isElement === true && hasControls),
          ),
        (shown) => {
          if (shown) {
            this.permitted = true;
          }
        },
        'observeShown',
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
