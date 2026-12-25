import { UMB_CONTENT_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/content-type';
import { UMB_DOCUMENT_TYPE_ENTITY_TYPE } from '@umbraco-cms/backoffice/document-type';
import type { UmbConditionConfigBase, UmbConditionControllerArguments } from '@umbraco-cms/backoffice/extension-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UmbConditionBase } from '@umbraco-cms/backoffice/extension-registry';

export type InDocumentTypeConditionConfig = UmbConditionConfigBase<'DocTypeRules.Condition.InDocumentType'>;

/**
 * Permitted when the nearest content type workspace around it is a document type workspace. Media and member types use
 * the same property settings, also when their workspace is opened on top of a document type.
 */
export class InDocumentTypeCondition extends UmbConditionBase<InDocumentTypeConditionConfig> {
  constructor(host: UmbControllerHost, args: UmbConditionControllerArguments<InDocumentTypeConditionConfig>) {
    super(host, args);

    this.consumeContext(UMB_CONTENT_TYPE_WORKSPACE_CONTEXT, (workspace) => {
      this.permitted = workspace?.getEntityType() === UMB_DOCUMENT_TYPE_ENTITY_TYPE;
    }).passContextAliasMatches();
  }
}

export { InDocumentTypeCondition as api };

declare global {
  interface UmbExtensionConditionConfigMap {
    docTypeRulesInDocumentType: InDocumentTypeConditionConfig;
  }
}
