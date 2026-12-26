import type { UmbConditionConfigBase, UmbConditionControllerArguments } from '@umbraco-cms/backoffice/extension-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UmbConditionBase } from '@umbraco-cms/backoffice/extension-registry';
import { mergeObservables } from '@umbraco-cms/backoffice/observable-api';
import { UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT } from '../effective/effective-rules.context-token.js';
import { shownByRules, type DisplayRule } from './shown-by-rules.js';

export type NotHiddenByRulesConditionConfig = UmbConditionConfigBase<'DocTypeRules.Condition.NotHiddenByRules'> & {
  /** What the condition is on: Umbraco's preview button or its links box. */
  rule: DisplayRule;
};

/**
 * Permitted once the rules of the open page's document type are known and do not hide what the condition is on. It
 * turns off again when another page is opened, until that page's rules are known. Umbraco's workspace actions and info
 * apps cope with that; a workspace view would not.
 */
export class NotHiddenByRulesCondition extends UmbConditionBase<NotHiddenByRulesConditionConfig> {
  constructor(host: UmbControllerHost, args: UmbConditionControllerArguments<NotHiddenByRulesConditionConfig>) {
    super(host, args);

    this.consumeContext(UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT, (context) => {
      this.observe(
        context && mergeObservables([context.rules, context.loadFailed], ([rules, loadFailed]) => ({ rules, loadFailed })),
        (state) => {
          this.permitted = state !== undefined && shownByRules(this.config.rule, state.rules, state.loadFailed);
        },
        'observeRules',
      );
    });
  }
}

export { NotHiddenByRulesCondition as api };

declare global {
  interface UmbExtensionConditionConfigMap {
    docTypeRulesNotHiddenByRules: NotHiddenByRulesConditionConfig;
  }
}
