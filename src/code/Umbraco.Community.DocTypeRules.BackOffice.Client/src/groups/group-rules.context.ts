import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UmbLocalizationController } from '@umbraco-cms/backoffice/localization-api';
import { UMB_NOTIFICATION_CONTEXT } from '@umbraco-cms/backoffice/notification';
import { UMB_DOCTYPE_BLOCK_RULES_CONTEXT } from '../effective/block-rules.context-token.js';
import { UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT } from '../effective/effective-rules.context-token.js';
import { notifyContainersUnsupportedOnce } from './containers-unsupported.js';
import { applyGroupRules } from './group-decisions.js';

type RulesContextToken = typeof UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT | typeof UMB_DOCTYPE_BLOCK_RULES_CONTEXT;

/**
 * Hides properties, tabs and groups and makes properties read-only for the current user's groups. A tidy-screen
 * feature, not access control. The manifests give the subclasses themselves and not an import of them: a context that
 * registers after the rules arrived makes hidden properties flash.
 */
class GroupRulesContext extends UmbControllerBase {
  #localize = new UmbLocalizationController(this);
  #notifications?: typeof UMB_NOTIFICATION_CONTEXT.TYPE;
  #unregister?: () => void;

  constructor(host: UmbControllerHost, token: RulesContextToken) {
    super(host);

    this.consumeContext(UMB_NOTIFICATION_CONTEXT, (notifications) => {
      this.#notifications = notifications;
    });

    this.consumeContext(token as typeof UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT, (context) => {
      this.#unregister?.();
      this.#unregister = context?.onApply((rules, target) => applyGroupRules(rules, target, this.#onUnsupported));
    });
  }

  override destroy(): void {
    this.#unregister?.();
    this.#unregister = undefined;
    super.destroy();
  }

  #onUnsupported = (): void => {
    const notifications = this.#notifications;

    // Without a way to tell the editor, a later call tries again.
    if (notifications) {
      notifyContainersUnsupportedOnce(() =>
        notifications.peek('warning', {
          data: { message: this.#localize.term('docTypeRules_containersUnsupported') },
        }),
      );
    }
  };
}

/** The user group rules on the page. */
export class GroupRulesDocumentContext extends GroupRulesContext {
  constructor(host: UmbControllerHost) {
    super(host, UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT);
  }
}

/** The user group rules on the content and the settings of a block. */
export class GroupRulesBlockContext extends GroupRulesContext {
  constructor(host: UmbControllerHost) {
    super(host, UMB_DOCTYPE_BLOCK_RULES_CONTEXT);
  }
}
