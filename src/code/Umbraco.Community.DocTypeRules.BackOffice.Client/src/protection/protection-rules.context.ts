import { UMB_ACTION_EVENT_CONTEXT } from '@umbraco-cms/backoffice/action';
import { UmbContextBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { EffectiveRulesLoader } from '../effective/effective-rules-loader.js';
import { RulesSavedEvent } from '../rules/rules-saved.event.js';
import { loadEffectiveRules } from '../rules/rules.api.js';
import { createLoadEffectiveRules } from '../rules/rules.requests.js';
import type { EffectiveRules } from '../rules/types.js';
import { UMB_DOCTYPE_PROTECTION_RULES_CONTEXT } from './protection-rules.context-token.js';

/**
 * Effective rules per document type for the whole backoffice, for the conditions on the actions of a page: a tree or
 * collection menu has no document workspace. A type is asked for once, and again after its rules were saved here.
 */
export class DocTypeRulesProtectionRulesContext extends UmbContextBase {
  #loader: EffectiveRulesLoader;
  #events?: typeof UMB_ACTION_EVENT_CONTEXT.TYPE;

  constructor(host: UmbControllerHost) {
    super(host, UMB_DOCTYPE_PROTECTION_RULES_CONTEXT);

    const send = createLoadEffectiveRules(this);
    this.#loader = new EffectiveRulesLoader(
      (uniques) => loadEffectiveRules(send, uniques),
      (message) => console.warn(message),
    );

    // Also runs without a context when this one is destroyed.
    this.consumeContext(UMB_ACTION_EVENT_CONTEXT, (context) => {
      this.#events?.removeEventListener(RulesSavedEvent.TYPE, this.#onRulesSaved);
      this.#events = context;
      context?.addEventListener(RulesSavedEvent.TYPE, this.#onRulesSaved);
    });
  }

  /** The rules of a document type; `undefined` when loading failed. */
  async forContentType(unique: string): Promise<EffectiveRules | undefined> {
    await this.#loader.load([unique]);
    return this.#loader.get(unique);
  }

  #onRulesSaved = (event: Event): void => {
    this.#loader.forget((event as RulesSavedEvent).unique);
  };
}

export { DocTypeRulesProtectionRulesContext as api };
