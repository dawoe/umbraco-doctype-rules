import { UMB_ACTION_EVENT_CONTEXT } from '@umbraco-cms/backoffice/action';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import {
  UMB_DOCUMENT_ENTITY_TYPE,
  UMB_DOCUMENT_ROOT_ENTITY_TYPE,
  UmbDocumentItemRepository,
} from '@umbraco-cms/backoffice/document';
import { UMB_ENTITY_CONTEXT } from '@umbraco-cms/backoffice/entity';
import {
  UmbRequestReloadChildrenOfEntityEvent,
  UmbRequestReloadStructureForEntityEvent,
} from '@umbraco-cms/backoffice/entity-action';
import type { UmbConditionConfigBase, UmbConditionControllerArguments } from '@umbraco-cms/backoffice/extension-api';
import { UmbConditionBase } from '@umbraco-cms/backoffice/extension-registry';
import { DocumentService } from '@umbraco-cms/backoffice/external/backend-api';
import { mergeObservables } from '@umbraco-cms/backoffice/observable-api';
import { tryExecute } from '@umbraco-cms/backoffice/resources';
import { RulesSavedEvent } from '../rules/rules-saved.event.js';
import { isActionPermitted, isPublished, type ProtectedAction } from './action-permitted.js';
import { UMB_DOCTYPE_PROTECTION_RULES_CONTEXT } from './protection-rules.context-token.js';

export type DocumentNotProtectedConditionConfig = UmbConditionConfigBase<'DocTypeRules.Condition.DocumentNotProtected'> & {
  rule: ProtectedAction;
};

/**
 * Not permitted when the rules of the page's document type take the configured action away. Permitted while that is
 * not known, also when the page or the rules cannot be loaded: the server refuses anyway, and hiding on failure would
 * take the actions away from every page.
 *
 * Umbraco keeps a menu once it is built, with its conditions, so this asks again when the page or its type's rules may
 * have changed.
 */
export class DocumentNotProtectedCondition extends UmbConditionBase<DocumentNotProtectedConditionConfig> {
  #items = new UmbDocumentItemRepository(this);
  #rules?: typeof UMB_DOCTYPE_PROTECTION_RULES_CONTEXT.TYPE;
  #unique?: string;
  #documentType?: string;
  #dependsOnPublished = false;
  #events?: typeof UMB_ACTION_EVENT_CONTEXT.TYPE;
  // Counts the checks, to drop what arrives for an earlier one.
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
          this.#documentType = undefined;
          this.#dependsOnPublished = false;
          // Nothing is known about another page; a check of the same page keeps the answer until it has a new one.
          this.permitted = true;
          void this.#check();
        },
        'observeEntity',
      );
    });

    this.consumeContext(UMB_ACTION_EVENT_CONTEXT, (context) => {
      this.#stopListening();
      this.#events = context;
      context?.addEventListener(UmbRequestReloadStructureForEntityEvent.TYPE, this.#onReload);
      context?.addEventListener(UmbRequestReloadChildrenOfEntityEvent.TYPE, this.#onReloadChildren);
      context?.addEventListener(RulesSavedEvent.TYPE, this.#onRulesSaved);
    });
  }

  override destroy(): void {
    this.#stopListening();
    super.destroy();
  }

  #stopListening(): void {
    this.#events?.removeEventListener(UmbRequestReloadStructureForEntityEvent.TYPE, this.#onReload);
    this.#events?.removeEventListener(UmbRequestReloadChildrenOfEntityEvent.TYPE, this.#onReloadChildren);
    this.#events?.removeEventListener(RulesSavedEvent.TYPE, this.#onRulesSaved);
    this.#events = undefined;
  }

  // What publish, unpublish and save and publish dispatch.
  #onReload = (event: Event): void => {
    const reload = event as UmbRequestReloadStructureForEntityEvent;

    if (reload.getEntityType() === UMB_DOCUMENT_ENTITY_TYPE && reload.getUnique() === this.#unique) {
      void this.#check();
    }
  };

  // Bulk publish and unpublish, and publish with descendants, dispatch only this, about the parent or an ancestor.
  #onReloadChildren = (event: Event): void => {
    const entityType = (event as UmbRequestReloadChildrenOfEntityEvent).getEntityType();

    if (
      this.#dependsOnPublished &&
      (entityType === UMB_DOCUMENT_ENTITY_TYPE || entityType === UMB_DOCUMENT_ROOT_ENTITY_TYPE)
    ) {
      void this.#check();
    }
  };

  #onRulesSaved = (event: Event): void => {
    // The type of the page is not known as long as no type has the rule.
    if (!this.#documentType || (event as RulesSavedEvent).unique === this.#documentType) {
      void this.#check();
    }
  };

  async #check(): Promise<void> {
    const request = ++this.#request;
    const unique = this.#unique;
    const rules = this.#rules;

    if (!unique || !rules) {
      this.permitted = true;
      return;
    }

    // Every listener of a save has to run first, the one that makes the rules context ask again included.
    await Promise.resolve();
    const types = request === this.#request ? await rules.getProtectedTypes() : undefined;

    if (request !== this.#request) {
      return;
    }

    // Umbraco runs this for every page in view, so the page is only looked up when a type has a rule that matters.
    if (
      !types ||
      isActionPermitted(this.config.rule, {
        preventUnpublish: types.preventUnpublish.size > 0,
        preventDelete: types.preventDelete.size > 0,
        published: true,
      })
    ) {
      this.#dependsOnPublished = false;
      this.permitted = true;
      return;
    }

    // The item is cached by Umbraco, which is fine for the document type only.
    const { data } = await this.#items.requestItems([unique]);
    const documentType = data?.[0]?.documentType.unique;

    if (request !== this.#request) {
      return;
    }

    if (!documentType) {
      this.permitted = true;
      return;
    }

    this.#documentType = documentType;

    const protection = {
      preventUnpublish: types.preventUnpublish.has(documentType),
      preventDelete: types.preventDelete.has(documentType),
    };
    // Only then is the published state needed, and asked for.
    this.#dependsOnPublished =
      this.config.rule === 'trash' && protection.preventUnpublish && !protection.preventDelete;
    let published = false;

    if (this.#dependsOnPublished) {
      const state = await this.#loadPublished(unique);

      if (request !== this.#request) {
        return;
      }

      if (state === undefined) {
        this.permitted = true;
        return;
      }

      published = state;
    }

    this.permitted = isActionPermitted(this.config.rule, { ...protection, published });
  }

  /**
   * Asks the server, `undefined` when that failed. Not through the item repository: Umbraco keeps the item it has when
   * a page is published or unpublished, as the server sends no event for that.
   */
  async #loadPublished(unique: string): Promise<boolean | undefined> {
    const { data } = await tryExecute(this, DocumentService.getItemDocument({ query: { id: [unique] } }), {
      disableNotifications: true,
    });
    const item = data?.[0];

    return item && isPublished(item.variants);
  }
}

export { DocumentNotProtectedCondition as api };

declare global {
  interface UmbExtensionConditionConfigMap {
    docTypeRulesDocumentNotProtected: DocumentNotProtectedConditionConfig;
  }
}
