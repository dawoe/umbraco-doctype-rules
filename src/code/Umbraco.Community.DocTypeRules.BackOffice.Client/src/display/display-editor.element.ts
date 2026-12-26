import { customElement, html, state } from '@umbraco-cms/backoffice/external/lit';
import type { UUIBooleanInputEvent } from '@umbraco-cms/backoffice/external/uui';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import type { DocTypeRulesDocumentEditorElement } from '../rules/extension-types.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules/rules-workspace.context-token.js';
import { displayChange, readDisplay, type DisplayMember } from './display-members.js';

/**
 * The switches on the Rules tab that take the preview button and the links box out of the content editor of a document
 * type's pages. They tidy the screen; nothing is enforced on the server.
 */
@customElement('doc-type-rules-display-editor')
export class DocTypeRulesDisplayEditorElement extends UmbLitElement implements DocTypeRulesDocumentEditorElement {
  #context?: typeof UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT.TYPE;

  @state()
  private _display = readDisplay(undefined);

  constructor() {
    super();

    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (context) => {
      this.#context = context;
      this.observe(context?.document, (document) => (this._display = readDisplay(document)), 'observeDocument');
    });
  }

  #renderSwitch(member: DisplayMember, mark: string) {
    const label = this.localize.term(`docTypeRules_${member}`);

    return html`<umb-property-layout label=${label} description=${this.localize.term(`docTypeRules_${member}Description`)}>
      <uui-toggle
        slot="editor"
        data-mark=${mark}
        label=${label}
        .checked=${this._display[member]}
        @change=${(event: UUIBooleanInputEvent) =>
          this.#context?.setDocument(displayChange(member, event.target.checked))}></uui-toggle>
    </umb-property-layout>`;
  }

  override render() {
    return html`<uui-box headline=${this.localize.term('docTypeRules_displayHeadline')}>
      ${this.#renderSwitch('hidePreview', 'dtr-hide-preview')}
      ${this.#renderSwitch('hideLinks', 'dtr-hide-links')}
    </uui-box>`;
  }
}

export default DocTypeRulesDisplayEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-display-editor': DocTypeRulesDisplayEditorElement;
  }
}
