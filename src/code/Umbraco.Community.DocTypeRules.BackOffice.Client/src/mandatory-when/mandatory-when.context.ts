import { UMB_BLOCK_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/block';
import { UmbContextBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UMB_DOCUMENT_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document';
import { type Observable, UmbArrayState, UmbBooleanState } from '@umbraco-cms/backoffice/observable-api';
import { UMB_DOCTYPE_BLOCK_RULES_CONTEXT } from '../effective/block-rules.context-token.js';
import type { ApplyEffectiveRules } from '../effective/current-document-rules.js';
import type { RulesTargetPart } from '../effective/effective-rules-target.js';
import { UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT } from '../effective/effective-rules.context-token.js';
import { MandatoryWhenFeature } from './mandatory-when-feature.js';
import { UMB_DOCTYPE_MANDATORY_WHEN_CONTEXT, type DocTypeRulesMandatoryWhenContext } from './mandatory-when.context-token.js';

/** Connects the feature to a context with rules; the logic is in `MandatoryWhenFeature`. */
abstract class MandatoryWhenContext extends UmbContextBase implements DocTypeRulesMandatoryWhenContext {
  protected readonly cultures = new UmbArrayState<string>([], (culture) => culture);
  // One for as long as the context lives: a property can ask before the rules context is there.
  #feature = new MandatoryWhenFeature(this.cultures.asObservable());
  #unregister: (() => void) | undefined;

  constructor(host: UmbControllerHost) {
    super(host, UMB_DOCTYPE_MANDATORY_WHEN_CONTEXT);
  }

  mandatory(datasetUnique: string | null | undefined, alias: string, culture: string | null): Observable<boolean> {
    const part = datasetUnique ? this.partOf(datasetUnique) : undefined;

    return part ? this.#feature.mandatory(part, alias, culture) : new UmbBooleanState(false).asObservable();
  }

  override destroy(): void {
    this.#useNoRules();
    // Before the states: it runs the context callbacks once more, without a context.
    super.destroy();
    this.#feature.destroy();
    this.cultures.destroy();
  }

  /** The part whose data set this is; `undefined` for one of something else, such as a data set inside a property. */
  protected abstract partOf(datasetUnique: string): RulesTargetPart | undefined;

  /** The callback for `consumeContext`, called with `undefined` when the context goes. */
  protected useRules(context: { onApply(callback: ApplyEffectiveRules): () => void } | undefined): void {
    this.#useNoRules();
    this.#unregister = context?.onApply((rules, target) => this.#feature.apply(rules, target));
  }

  #useNoRules(): void {
    this.#unregister?.();
    this.#unregister = undefined;
    this.#feature.stop();
  }
}

/** Knows which properties of the page in the surrounding workspace are mandatory by a condition. */
export class DocTypeRulesMandatoryWhenDocumentContext extends MandatoryWhenContext {
  #workspace: typeof UMB_DOCUMENT_WORKSPACE_CONTEXT.TYPE | undefined;

  constructor(host: UmbControllerHost) {
    super(host);

    this.consumeContext(UMB_DOCUMENT_WORKSPACE_CONTEXT, (workspace) => {
      this.#workspace = workspace;

      // Nothing to decide for a workspace that goes.
      if (workspace) {
        // Empty until Umbraco loaded the languages.
        this.observe(
          workspace.languages,
          (languages) => this.cultures.setValue(languages.map(({ unique }) => unique)),
          'observeLanguages',
        );
      }
    });
    this.consumeContext(UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT, (context) => this.useRules(context));
  }

  protected override partOf(datasetUnique: string): RulesTargetPart | undefined {
    return this.#workspace?.getUnique() === datasetUnique ? 'document' : undefined;
  }
}

/** Knows which properties of the block in the surrounding workspace are mandatory, in its content and its settings. */
export class DocTypeRulesMandatoryWhenBlockContext extends MandatoryWhenContext {
  #block: typeof UMB_BLOCK_WORKSPACE_CONTEXT.TYPE | undefined;

  constructor(host: UmbControllerHost) {
    super(host);

    this.consumeContext(UMB_BLOCK_WORKSPACE_CONTEXT, (block) => {
      this.#block = block;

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

  protected override partOf(datasetUnique: string): RulesTargetPart | undefined {
    return (['content', 'settings'] as const).find((part) => this.#block?.[part].getUnique() === datasetUnique);
  }
}
