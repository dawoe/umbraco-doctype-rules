import { UMB_BLOCK_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/block';
import { UmbContextBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { BlockPropertyListHold } from './block-property-list-hold.js';
import { UMB_DOCTYPE_BLOCK_RULES_CONTEXT } from './block-rules.context-token.js';
import { ContentTypeRulesSource } from './content-type-rules-source.js';
import { CurrentDocumentRules, type ApplyEffectiveRules } from './current-document-rules.js';
import { UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT } from './effective-rules.context-token.js';
import { EffectiveRulesTarget } from './effective-rules-target.js';

const PARTS = ['content', 'settings'] as const;

/**
 * The effective rules of the content and the settings of the block in the surrounding workspace, for the features that
 * enforce them. The page's context loads and keeps the rules. It also repairs Umbraco's property list of a block; for
 * that it must exist before the list does, so the manifest gives this class itself and not an import of it.
 */
export class DocTypeRulesBlockRulesContext extends UmbContextBase {
  #page: typeof UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT.TYPE | undefined;
  #block: typeof UMB_BLOCK_WORKSPACE_CONTEXT.TYPE | undefined;
  #holds: BlockPropertyListHold[] = [];
  /** One per part while there are a block and a page. */
  #current: CurrentDocumentRules[] = [];
  /** The callbacks of the features, with what unregisters them from the parts. */
  #callbacks = new Map<ApplyEffectiveRules, Array<() => void>>();

  constructor(host: UmbControllerHost) {
    super(host, UMB_DOCTYPE_BLOCK_RULES_CONTEXT);

    this.consumeContext(UMB_BLOCK_WORKSPACE_CONTEXT, (block) => {
      this.#disconnect();
      this.#holds.forEach((hold) => hold.destroy());
      // Here, before anything asynchronous, and whether there are rules or not: Umbraco's list runs right after this.
      this.#holds = block ? PARTS.map((part) => new BlockPropertyListHold(block[part])) : [];
      this.#holds.forEach((hold) => hold.start());
      this.#block = block;
      this.#connect();
    });

    this.consumeContext(UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT, (page) => {
      this.#disconnect();
      this.#page = page;
      this.#connect();
    });
  }

  /**
   * Registers what applies the rules to the block. It runs for the content part and the settings part, each with its
   * own rules and target, and with `undefined` while a part has none. Returns what unregisters the callback.
   */
  onApply(callback: ApplyEffectiveRules): () => void {
    this.#callbacks.set(callback, this.#current.map((current) => current.onApply(callback)));

    return () => {
      this.#callbacks.get(callback)?.forEach((unregister) => unregister());
      this.#callbacks.delete(callback);
    };
  }

  override destroy(): void {
    // First: no callback runs for a block that closes, and its guards are left alone from here on.
    this.#current.forEach((current) => current.destroy());
    this.#current = [];
    this.#holds.forEach((hold) => hold.destroy());
    this.#holds = [];
    this.#callbacks.clear();
    this.#block = undefined;
    // It runs the context callbacks above once more, without a context.
    super.destroy();
  }

  #connect(): void {
    const page = this.#page;
    const block = this.#block;

    if (!page || !block) {
      return;
    }

    this.#current = PARTS.map((part) => {
      const manager = block[part];
      const current = new CurrentDocumentRules(
        new ContentTypeRulesSource((unique) => page.forContentType(unique)),
        // Nothing shows the state of a block; the page's context reports a failure.
        () => {},
        (...message) => console.warn(...message),
      );
      current.useTarget(new EffectiveRulesTarget(part, manager, () => manager.validation));
      this.#callbacks.forEach((unregister, callback) => unregister.push(current.onApply(callback)));

      return current;
    });

    this.#current.forEach((current, index) => {
      this.observe(
        block[PARTS[index]].contentTypeId,
        (contentType) => void current.show(contentType),
        `observeElementType-${PARTS[index]}`,
      );
    });
  }

  /** The callbacks clean up the block that goes, while its guards still work. */
  #disconnect(): void {
    PARTS.forEach((part) => this.observe(undefined, undefined, `observeElementType-${part}`));
    this.#current.forEach((current) => {
      void current.show(undefined);
      current.destroy();
    });
    this.#current = [];
  }
}
