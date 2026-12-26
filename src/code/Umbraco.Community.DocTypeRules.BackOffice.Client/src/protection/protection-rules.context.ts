import { UMB_ACTION_EVENT_CONTEXT } from '@umbraco-cms/backoffice/action';
import { UmbContextBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { RulesSavedEvent } from '../rules/rules-saved.event.js';
import { loadProtectedTypes, type LoadProtectedTypesSend } from '../rules/rules.api.js';
import { createLoadProtectedTypes } from '../rules/rules.requests.js';
import type { ProtectedTypes } from '../rules/types.js';
import { UMB_DOCTYPE_PROTECTION_RULES_CONTEXT } from './protection-rules.context-token.js';

/**
 * Which document types have a protection rule, for the conditions on the actions of a page anywhere in the backoffice:
 * a tree or collection menu has no document workspace. Asked for once, and again after rules were saved here.
 */
export class DocTypeRulesProtectionRulesContext extends UmbContextBase {
  #send: LoadProtectedTypesSend;
  #types?: Promise<ProtectedTypes | undefined>;
  #events?: typeof UMB_ACTION_EVENT_CONTEXT.TYPE;

  constructor(host: UmbControllerHost) {
    super(host, UMB_DOCTYPE_PROTECTION_RULES_CONTEXT);

    this.#send = createLoadProtectedTypes(this);

    // Also runs without a context when this one is destroyed.
    this.consumeContext(UMB_ACTION_EVENT_CONTEXT, (context) => {
      this.#events?.removeEventListener(RulesSavedEvent.TYPE, this.#onRulesSaved);
      this.#events = context;
      context?.addEventListener(RulesSavedEvent.TYPE, this.#onRulesSaved);
    });
  }

  /** The protected document types; `undefined` when loading failed, and then the next call asks again. */
  getProtectedTypes(): Promise<ProtectedTypes | undefined> {
    if (!this.#types) {
      const types = this.#load();
      this.#types = types;
      void types.then((answer) => {
        // Not when rules were saved in the meantime: then there is a newer request.
        if (!answer && this.#types === types) {
          this.#types = undefined;
        }
      });
    }

    return this.#types;
  }

  async #load(): Promise<ProtectedTypes | undefined> {
    const types = await loadProtectedTypes(this.#send);

    if (!types) {
      console.warn('Doctype Rules: the protected document types could not be loaded, so no action is hidden.');
    }

    return types;
  }

  #onRulesSaved = (): void => {
    this.#types = undefined;
  };
}

export { DocTypeRulesProtectionRulesContext as api };
