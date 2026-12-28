import { UMB_BLOCK_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/block';
import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UMB_DOCUMENT_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document';
import { UmbArrayState } from '@umbraco-cms/backoffice/observable-api';
import { UMB_DOCTYPE_BLOCK_RULES_CONTEXT } from '../effective/block-rules.context-token.js';
import type { ApplyEffectiveRules } from '../effective/current-document-rules.js';
import { UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT } from '../effective/effective-rules.context-token.js';
import { ShowWhenFeature } from './show-when-feature.js';

/** Connects the feature to a context with rules; the logic is in `ShowWhenFeature`. */
abstract class ShowWhenContext extends UmbControllerBase {
  protected readonly cultures = new UmbArrayState<string>([], (culture) => culture);
  #feature: ShowWhenFeature | undefined;
  #unregister: (() => void) | undefined;

  /** The callback for `consumeContext`, called with `undefined` when the context goes. */
  protected useRules(context: { onApply(callback: ApplyEffectiveRules): () => void } | undefined): void {
    this.#stop();

    if (context) {
      const feature = new ShowWhenFeature(this.cultures.asObservable());
      this.#feature = feature;
      this.#unregister = context.onApply((rules, target) => feature.apply(rules, target));
    }
  }

  override destroy(): void {
    this.#stop();
    // Before the state: it runs the context callbacks once more, without a context.
    super.destroy();
    this.cultures.destroy();
  }

  #stop(): void {
    this.#unregister?.();
    this.#unregister = undefined;
    this.#feature?.destroy();
    this.#feature = undefined;
  }
}

/** Shows and hides the properties of the page in the surrounding workspace. */
export class DocTypeRulesShowWhenDocumentContext extends ShowWhenContext {
  constructor(host: UmbControllerHost) {
    super(host);

    this.consumeContext(UMB_DOCUMENT_WORKSPACE_CONTEXT, (workspace) => {
      // Nothing to decide for a workspace that goes: its guards go too.
      if (workspace) {
        // Empty until Umbraco loaded the languages; a page that varies shows no properties before that.
        this.observe(
          workspace.languages,
          (languages) => this.cultures.setValue(languages.map(({ unique }) => unique)),
          'observeLanguages',
        );
      }
    });
    this.consumeContext(UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT, (context) => this.useRules(context));
  }
}

/** Shows and hides the properties of the block in the surrounding workspace, in its content and in its settings. */
export class DocTypeRulesShowWhenBlockContext extends ShowWhenContext {
  constructor(host: UmbControllerHost) {
    super(host);

    this.consumeContext(UMB_BLOCK_WORKSPACE_CONTEXT, (block) => {
      // As for a page.
      if (block) {
        // Undefined until the element type is known, and without a culture when the element type does not vary.
        this.observe(
          block.variantId,
          (variantId) => this.cultures.setValue(variantId?.culture ? [variantId.culture] : []),
          'observeVariantId',
        );
      }
    });
    this.consumeContext(UMB_DOCTYPE_BLOCK_RULES_CONTEXT, (context) => this.useRules(context));
  }
}
