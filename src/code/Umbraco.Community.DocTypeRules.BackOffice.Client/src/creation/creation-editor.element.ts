import { customElement, html, nothing, state } from '@umbraco-cms/backoffice/external/lit';
import type { UUISelectEvent } from '@umbraco-cms/backoffice/external/uui';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import type { UmbInputDocumentTypeElement } from '@umbraco-cms/backoffice/document-type';
// Registers umb-input-document-type.
import '@umbraco-cms/backoffice/document-type';
import type { DocTypeRulesDocumentEditorElement } from '../rules/extension-types.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules/rules-workspace.context-token.js';
import { CREATION_MODES, creationChange, readCreation, type CreationValue } from './creation-members.js';

// uui-select keeps the empty value for its placeholder, so "no restriction" needs a value of its own.
const NONE = 'none';

const MODE_TERMS = {
  onceInCms: 'docTypeRules_creationOnceInCms',
  onceUnderParent: 'docTypeRules_creationOnceUnderParent',
  onceUnderAncestor: 'docTypeRules_creationOnceUnderAncestor',
} as const;

/**
 * The creation restriction on the Rules tab of a document type: how often a page of the type may be created, and for
 * "once under an ancestor" the document types that mark the part of the site.
 */
@customElement('doc-type-rules-creation-editor')
export class DocTypeRulesCreationEditorElement extends UmbLitElement implements DocTypeRulesDocumentEditorElement {
  #context?: typeof UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT.TYPE;

  @state()
  private _creation = readCreation(undefined);

  constructor() {
    super();

    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (context) => {
      this.#context = context;
      this.observe(context?.document, (document) => (this._creation = readCreation(document)), 'observeDocument');
    });
  }

  #set(value: CreationValue) {
    this.#context?.setDocument(creationChange(value));
  }

  #onModeChange(event: UUISelectEvent) {
    const mode = CREATION_MODES.find((known) => known === event.target.value);
    this.#set({ ...this._creation, mode });
  }

  #onBoundaryTypesChange(event: Event) {
    this.#set({ ...this._creation, boundaryTypes: (event.target as UmbInputDocumentTypeElement).selection });
  }

  #renderMode() {
    const label = this.localize.term('docTypeRules_creationMode');
    const options = [
      { value: NONE, name: this.localize.term('docTypeRules_creationNone') },
      ...CREATION_MODES.map((mode) => ({ value: mode, name: this.localize.term(MODE_TERMS[mode]) })),
    ].map((option) => ({ ...option, selected: option.value === (this._creation.mode ?? NONE) }));

    return html`<umb-property-layout label=${label}>
      <uui-select
        slot="editor"
        data-mark="dtr-creation-mode"
        label=${label}
        .options=${options}
        @change=${this.#onModeChange}></uui-select>
    </umb-property-layout>`;
  }

  #renderBoundaryTypes() {
    if (this._creation.mode !== 'onceUnderAncestor') {
      return nothing;
    }

    return html`<umb-property-layout
      label=${this.localize.term('docTypeRules_creationBoundaries')}
      description=${this.localize.term('docTypeRules_creationBoundariesDescription')}>
      <umb-input-document-type
        slot="editor"
        data-mark="dtr-creation-boundaries"
        .documentTypesOnly=${true}
        .selection=${this._creation.boundaryTypes}
        @change=${this.#onBoundaryTypesChange}></umb-input-document-type>
    </umb-property-layout>`;
  }

  override render() {
    return html`<uui-box headline=${this.localize.term('docTypeRules_creationHeadline')}>
      ${this.#renderMode()} ${this.#renderBoundaryTypes()}
    </uui-box>`;
  }
}

export default DocTypeRulesCreationEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-creation-editor': DocTypeRulesCreationEditorElement;
  }
}
