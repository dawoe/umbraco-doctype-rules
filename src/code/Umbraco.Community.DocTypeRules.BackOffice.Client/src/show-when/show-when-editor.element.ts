import { customElement } from '@umbraco-cms/backoffice/external/lit';
import { DocTypeRulesConditionEditorElement } from '../conditions/condition-editor.element.js';

/** "Show only when" in the property settings. */
@customElement('doc-type-rules-show-when-editor')
export class DocTypeRulesShowWhenEditorElement extends DocTypeRulesConditionEditorElement {
  protected readonly member = 'showWhen';
  protected readonly mark = 'dtr-show-when';
  protected readonly headline = 'docTypeRules_showWhenHeadline';
  protected readonly description = 'docTypeRules_showWhenDescription';
  protected readonly notAvailable = 'docTypeRules_notAvailableMandatory';
}

export default DocTypeRulesShowWhenEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-show-when-editor': DocTypeRulesShowWhenEditorElement;
  }
}
