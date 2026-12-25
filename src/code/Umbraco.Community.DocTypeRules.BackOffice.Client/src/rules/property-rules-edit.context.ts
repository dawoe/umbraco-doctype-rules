import { UmbContextBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UMB_MODAL_CONTEXT } from '@umbraco-cms/backoffice/modal';
import { UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/property-type';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from './rules-workspace.context-token.js';

/**
 * Lives as long as the property settings are open, whichever tab is shown, and treats rule edits made there like
 * Umbraco treats the property's own: Submit keeps them, closing discards them.
 */
export class DocTypeRulesPropertyEditContext extends UmbContextBase {
  #modal?: typeof UMB_MODAL_CONTEXT.TYPE;
  #rules?: typeof UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT.TYPE;
  #unique?: string;
  #holding = false;

  constructor(host: UmbControllerHost) {
    super(host, 'DocTypeRules.PropertyEditContext');

    this.consumeContext(UMB_MODAL_CONTEXT, (modal) => {
      this.#modal = modal;
      this.#hold();
    });

    this.consumeContext(UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT, (workspace) => {
      this.observe(
        workspace?.unique,
        (unique) => {
          this.#unique = unique;
          this.#hold();
        },
        'observeUnique',
      );
    });

    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (rules) => {
      this.#rules = rules;
      this.#hold();
    });
  }

  #hold(): void {
    if (this.#holding || !this.#modal || !this.#rules || !this.#unique) {
      return;
    }

    this.#holding = true;
    const hold = this.#rules.holdProperty(this.#unique);
    // Resolves on Submit and rejects on every other way of closing: the button, Escape and browser back.
    this.#modal.onSubmit().then(hold.keep, hold.discard);
  }
}

export { DocTypeRulesPropertyEditContext as api };
