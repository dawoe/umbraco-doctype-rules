import { customElement, html, property } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';

/** Stands in the place of a control that cannot be used, and says why. */
@customElement('doc-type-rules-not-available')
export class DocTypeRulesNotAvailableElement extends UmbLitElement {
  /** The localization key of the reason. */
  @property()
  reason = 'docTypeRules_notAvailableMandatory';

  override render() {
    return html`<p data-mark="dtr-not-available">${this.localize.term(this.reason)}</p>`;
  }
}

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-not-available': DocTypeRulesNotAvailableElement;
  }
}
