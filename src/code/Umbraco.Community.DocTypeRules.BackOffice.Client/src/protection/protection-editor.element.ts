import { customElement, html, state } from '@umbraco-cms/backoffice/external/lit';
import type { UUIBooleanInputEvent } from '@umbraco-cms/backoffice/external/uui';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import type { DocTypeRulesDocumentEditorElement } from '../rules/extension-types.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules/rules-workspace.context-token.js';
import { protectionChange, readProtection, type ProtectionMember } from './protection-members.js';

/** The switches on the Rules tab that protect the pages of a document type against unpublish and delete. */
@customElement('doc-type-rules-protection-editor')
export class DocTypeRulesProtectionEditorElement extends UmbLitElement implements DocTypeRulesDocumentEditorElement {
  #context?: typeof UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT.TYPE;

  @state()
  private _protection = readProtection(undefined);

  constructor() {
    super();

    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (context) => {
      this.#context = context;
      this.observe(context?.document, (document) => (this._protection = readProtection(document)), 'observeDocument');
    });
  }

  #renderSwitch(member: ProtectionMember, mark: string) {
    const label = this.localize.term(`docTypeRules_${member}`);

    return html`<umb-property-layout label=${label} description=${this.localize.term(`docTypeRules_${member}Description`)}>
      <uui-toggle
        slot="editor"
        data-mark=${mark}
        label=${label}
        .checked=${this._protection[member]}
        @change=${(event: UUIBooleanInputEvent) =>
          this.#context?.setDocument(protectionChange(member, event.target.checked))}></uui-toggle>
    </umb-property-layout>`;
  }

  override render() {
    return html`<uui-box headline=${this.localize.term('docTypeRules_protectionHeadline')}>
      ${this.#renderSwitch('preventUnpublish', 'dtr-prevent-unpublish')}
      ${this.#renderSwitch('preventDelete', 'dtr-prevent-delete')}
    </uui-box>`;
  }
}

export default DocTypeRulesProtectionEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-protection-editor': DocTypeRulesProtectionEditorElement;
  }
}
