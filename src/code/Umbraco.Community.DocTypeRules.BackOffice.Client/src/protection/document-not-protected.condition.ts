import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UMB_DOCUMENT_ENTITY_TYPE, UmbDocumentItemRepository } from '@umbraco-cms/backoffice/document';
import { UMB_ENTITY_CONTEXT } from '@umbraco-cms/backoffice/entity';
import type { UmbConditionConfigBase, UmbConditionControllerArguments } from '@umbraco-cms/backoffice/extension-api';
import { UmbConditionBase } from '@umbraco-cms/backoffice/extension-registry';
import { mergeObservables } from '@umbraco-cms/backoffice/observable-api';
import { readProtection } from './protection-members.js';
import { isActionPermitted, isPublished, type ProtectedAction } from './action-permitted.js';
import { UMB_DOCTYPE_PROTECTION_RULES_CONTEXT } from './protection-rules.context-token.js';

export type DocumentNotProtectedConditionConfig = UmbConditionConfigBase<'DocTypeRules.Condition.DocumentNotProtected'> & {
  rule: ProtectedAction;
};

/**
 * Not permitted when the rules of the page's document type take the configured action away. Permitted while that is
 * not known, also when the page or the rules cannot be loaded: the server refuses anyway, and hiding on failure would
 * take the actions away from every page.
 */
export class DocumentNotProtectedCondition extends UmbConditionBase<DocumentNotProtectedConditionConfig> {
  #items = new UmbDocumentItemRepository(this);
  #rules?: typeof UMB_DOCTYPE_PROTECTION_RULES_CONTEXT.TYPE;
  #unique?: string;
  // Counts the pages looked at, to drop what arrives for an earlier one.
  #request = 0;

  constructor(host: UmbControllerHost, args: UmbConditionControllerArguments<DocumentNotProtectedConditionConfig>) {
    super(host, args);
    this.permitted = true;

    this.consumeContext(UMB_DOCTYPE_PROTECTION_RULES_CONTEXT, (context) => {
      this.#rules = context;
      void this.#check();
    });

    this.consumeContext(UMB_ENTITY_CONTEXT, (context) => {
      this.observe(
        context &&
          mergeObservables([context.entityType, context.unique], ([entityType, unique]) =>
            // The actions are shared with other entity types: only documents have these rules.
            entityType === UMB_DOCUMENT_ENTITY_TYPE && unique ? unique : undefined,
          ),
        (unique) => {
          this.#unique = unique;
          void this.#check();
        },
        'observeEntity',
      );
    });
  }

  async #check(): Promise<void> {
    const request = ++this.#request;
    const unique = this.#unique;
    const rules = this.#rules;
    this.permitted = true;

    if (!unique || !rules) {
      return;
    }

    const { data, asObservable } = await this.#items.requestItems([unique]);
    const documentType = data?.[0]?.documentType.unique;

    if (request !== this.#request || !documentType) {
      return;
    }

    const items = asObservable();
    const effective = await rules.forContentType(documentType);

    if (request !== this.#request || !effective) {
      return;
    }

    const protection = readProtection(effective.document);
    const apply = (found: typeof data) => {
      const item = found?.find((candidate) => candidate.unique === unique);

      if (request === this.#request) {
        this.permitted =
          !item || isActionPermitted(this.config.rule, { ...protection, published: isPublished(item.variants) });
      }
    };

    if (items) {
      // Follows a publish or unpublish of the page.
      this.observe(items, apply, 'observeItem');
    } else {
      apply(data);
    }
  }
}

export { DocumentNotProtectedCondition as api };

declare global {
  interface UmbExtensionConditionConfigMap {
    docTypeRulesDocumentNotProtected: DocumentNotProtectedConditionConfig;
  }
}
