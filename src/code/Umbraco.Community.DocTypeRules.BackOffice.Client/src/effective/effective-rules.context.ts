import { UmbContextBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UMB_DOCUMENT_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document';
import { mergeObservables, UmbBooleanState, UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import { loadEffectiveRules } from '../rules/rules.api.js';
import { createLoadEffectiveRules } from '../rules/rules.requests.js';
import type { EffectiveRules } from '../rules/types.js';
import { CurrentDocumentRules, type ApplyEffectiveRules } from './current-document-rules.js';
import { EffectiveRulesLoader } from './effective-rules-loader.js';
import { UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT } from './effective-rules.context-token.js';

/**
 * The effective rules of the document in the surrounding workspace, for the features that enforce them. It only
 * connects `CurrentDocumentRules` to Umbraco; the logic is in that and in the loader.
 */
export class DocTypeRulesEffectiveRulesContext extends UmbContextBase {
  #rules = new UmbObjectState<EffectiveRules | undefined>(undefined);
  #loadFailed = new UmbBooleanState(false);

  /** The rules of the document's type, `undefined` while they load, after loading failed and without a document. */
  readonly rules = this.#rules.asObservable();
  /** Whether loading the rules of the document's type failed. */
  readonly loadFailed = this.#loadFailed.asObservable();

  #current: CurrentDocumentRules;

  constructor(host: UmbControllerHost) {
    super(host, UMB_DOCTYPE_EFFECTIVE_RULES_CONTEXT);

    const send = createLoadEffectiveRules(this);
    const warn = (...message: unknown[]) => console.warn(...message);
    this.#current = new CurrentDocumentRules(
      new EffectiveRulesLoader((uniques) => loadEffectiveRules(send, uniques), warn),
      ({ rules, loadFailed }) => {
        this.#rules.setValue(rules);
        this.#loadFailed.setValue(loadFailed);
      },
      warn,
    );

    this.consumeContext(UMB_DOCUMENT_WORKSPACE_CONTEXT, (workspace) => {
      this.observe(
        // Umbraco keeps the workspace when another document is opened. The type is only taken from data that belongs
        // to the document the workspace is on; a change of either starts over, also after the workspace reset itself.
        workspace &&
          mergeObservables([workspace.unique, workspace.data], ([unique, data]) => ({
            unique,
            documentType: data && data.unique === unique ? data.documentType.unique : undefined,
          })),
        (open) => void this.#current.show(open?.documentType),
        'observeDocumentType',
      );
    });
  }

  /**
   * Registers what applies the rules to the workspace, for example by adding guard rules. It runs after every change
   * of the open document or its type (the workspace has then dropped its guard rules) and after the rules loaded, with
   * `undefined` while there are none. Remove what an earlier call added. Returns what unregisters the callback.
   */
  onApply(callback: ApplyEffectiveRules): () => void {
    return this.#current.onApply(callback);
  }

  /** The rules of any document type, for example the element type of a block; `undefined` when loading failed. */
  forContentType(unique: string): Promise<EffectiveRules | undefined> {
    return this.#current.forContentType(unique);
  }

  override destroy(): void {
    // First: no callback runs for a workspace that closes.
    this.#current.destroy();
    // Before the states: it runs the context callback above once more, without a context, and that sets the states.
    super.destroy();
    this.#rules.destroy();
    this.#loadFailed.destroy();
  }
}

export { DocTypeRulesEffectiveRulesContext as api };
