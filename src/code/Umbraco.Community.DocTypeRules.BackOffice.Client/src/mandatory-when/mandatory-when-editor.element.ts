import { customElement } from '@umbraco-cms/backoffice/external/lit';
import { DocTypeRulesConditionEditorElement } from '../conditions/condition-editor.element.js';

/** "Mandatory when" in the property settings. */
@customElement('doc-type-rules-mandatory-when-editor')
export class DocTypeRulesMandatoryWhenEditorElement extends DocTypeRulesConditionEditorElement {
  protected readonly member = 'mandatoryWhen';
  protected readonly mark = 'dtr-mandatory-when';
  protected readonly headline = 'docTypeRules_mandatoryWhenHeadline';
  protected readonly description = 'docTypeRules_mandatoryWhenDescription';
  protected readonly notAvailable = 'docTypeRules_mandatoryWhenNotAvailable';
}

export default DocTypeRulesMandatoryWhenEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-mandatory-when-editor': DocTypeRulesMandatoryWhenEditorElement;
  }
}
