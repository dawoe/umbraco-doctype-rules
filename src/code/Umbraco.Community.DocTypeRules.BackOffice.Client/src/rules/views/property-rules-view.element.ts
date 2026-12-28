import { css, customElement, html, state } from '@umbraco-cms/backoffice/external/lit';
import type { UmbExtensionElementInitializer } from '@umbraco-cms/backoffice/extension-api';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/property-type';
import type { UmbWorkspaceViewElement } from '@umbraco-cms/backoffice/workspace';
import type { DocTypeRulesPropertyEditorElement } from '../extension-types.js';
import { propertyWarnings } from '../rule-warnings.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules-workspace.context-token.js';
import type { RuleWarning } from '../types.js';
import './not-available.element.js';
import { renderRulesView } from './render-rules-view.js';
import { renderWarnings, warningStyles } from './render-warnings.js';
import { applyPropertyIdentity, propertyIdentity, rulesViewState, type PropertyIdentity } from './rules-view-state.js';

/**
 * The Rules tab of the property settings: it shows the registered `docTypeRulesPropertyEditor` controls. It holds no
 * rules itself; the controls work on the draft of the document type around the property settings.
 */
@customElement('doc-type-rules-property-rules-view')
export class DocTypeRulesPropertyRulesViewElement extends UmbLitElement implements UmbWorkspaceViewElement {
  @state()
  private _ready = false;

  @state()
  private _loadFailed = false;

  @state()
  private _identity?: PropertyIdentity;

  @state()
  private _warnings: RuleWarning[] = [];

  constructor() {
    super();

    this.consumeContext(UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT, (context) => {
      this.observe(context?.data, (data) => (this._identity = propertyIdentity(data)), 'observeData');
    });

    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (context) => {
      this.observe(context?.ready, (ready) => (this._ready = !!ready), 'observeReady');
      this.observe(context?.loadFailed, (loadFailed) => (this._loadFailed = !!loadFailed), 'observeLoadFailed');
      this.observe(context?.warnings, (warnings) => (this._warnings = warnings ?? []), 'observeWarnings');
    }).passContextAliasMatches();
  }

  override render() {
    const identity = this._identity;

    return renderRulesView(
      (key) => this.localize.term(key),
      'docTypeRules_propertyRulesTab',
      rulesViewState(this._ready && !!identity, this._loadFailed),
      () => html`${renderWarnings(propertyWarnings(this._warnings, identity?.propertyUnique))}<umb-extension-slot
        type="docTypeRulesPropertyEditor"
        .props=${identity}
        .renderMethod=${(extension: UmbExtensionElementInitializer) => {
          const element = extension.component as DocTypeRulesPropertyEditorElement | undefined;
          if (element) {
            applyPropertyIdentity(element, identity!);
          }
          return element;
        }}>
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

export default DocTypeRulesPropertyRulesViewElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-property-rules-view': DocTypeRulesPropertyRulesViewElement;
  }
}
