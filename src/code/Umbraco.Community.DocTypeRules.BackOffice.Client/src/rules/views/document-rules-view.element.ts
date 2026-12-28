import { umbExtensionsRegistry } from '@umbraco-cms/backoffice/extension-registry';
import { css, customElement, html, state } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import type { UmbWorkspaceViewElement } from '@umbraco-cms/backoffice/workspace';
import { isForElementTypes, observeHasElementTypeControls } from '../element-type-controls.js';
import { documentWarnings } from '../rule-warnings.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules-workspace.context-token.js';
import type { RuleWarning } from '../types.js';
import './not-available.element.js';
import { renderRulesView } from './render-rules-view.js';
import { renderWarnings, warningStyles } from './render-warnings.js';
import { rulesViewState } from './rules-view-state.js';

/**
 * The Rules tab of a document type: it shows the registered `docTypeRulesDocumentEditor` controls, for an element type
 * only those that are for element types.
 */
@customElement('doc-type-rules-document-rules-view')
export class DocTypeRulesDocumentRulesViewElement extends UmbLitElement implements UmbWorkspaceViewElement {
  @state()
  private _ready = false;

  @state()
  private _loadFailed = false;

  @state()
  private _isElement?: boolean;

  @state()
  private _hasElementTypeControls = false;

  @state()
  private _warnings: RuleWarning[] = [];

  constructor() {
    super();

    this.observe(
      observeHasElementTypeControls(umbExtensionsRegistry),
      (has) => (this._hasElementTypeControls = has),
      'observeElementTypeControls',
    );

    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (context) => {
      this.observe(context?.ready, (ready) => (this._ready = !!ready), 'observeReady');
      this.observe(context?.loadFailed, (loadFailed) => (this._loadFailed = !!loadFailed), 'observeLoadFailed');
      this.observe(context?.isElement, (isElement) => (this._isElement = isElement), 'observeIsElement');
      this.observe(context?.warnings, (warnings) => (this._warnings = warnings ?? []), 'observeWarnings');
    });
  }

  override render() {
    return renderRulesView(
      (key) => this.localize.term(key),
      'docTypeRules_rulesTab',
      // No controls before it is known what kind of type this is: the rules can arrive before the document type.
      rulesViewState(
        this._ready && this._isElement !== undefined,
        this._loadFailed,
        this._isElement,
        this._hasElementTypeControls,
      ),
      // The filter has to be the same function on every render: a new one makes the slot create the controls again.
      () => html`${renderWarnings(documentWarnings(this._warnings))}<umb-extension-slot
        type="docTypeRulesDocumentEditor"
        .filter=${this._isElement ? isForElementTypes : undefined}
      >
        <p>${this.localize.term('docTypeRules_noRules')}</p>
      </umb-extension-slot>`,
    );
  }

  static override styles = [
    css`
      :host {
        display: block;
        padding: var(--uui-size-layout-1);
      }
    `,
    warningStyles,
  ];
}

export default DocTypeRulesDocumentRulesViewElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-document-rules-view': DocTypeRulesDocumentRulesViewElement;
  }
}
