import { customElement, html, nothing, property, state } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/property-type';
import type { DocTypeRulesPropertyEditorElement } from '../rules/extension-types.js';
import { observePropertyMandatory } from '../rules/property-mandatory.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules/rules-workspace.context-token.js';
import '../rules/views/not-available.element.js';
import type { DocTypeRulesUserGroupInputElement } from './user-group-input.element.js';
import './user-group-input.element.js';

type GroupsMember = 'hideForGroups' | 'readOnlyForGroups';

/**
 * The user group rules in the settings of a property: for which groups it is hidden, and for which it is read-only.
 * They tidy the screen; nothing is enforced on the server.
 */
@customElement('doc-type-rules-property-groups-editor')
export class DocTypeRulesPropertyGroupsEditorElement extends UmbLitElement implements DocTypeRulesPropertyEditorElement {
  #context?: typeof UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT.TYPE;

  @property()
  propertyUnique?: string;

  @property()
  propertyAlias = '';

  @state()
  private _mandatory = false;

  constructor() {
    super();

    this.consumeContext(UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT, (workspace) => {
      this.observe(
        workspace && observePropertyMandatory(workspace),
        (mandatory) => (this._mandatory = !!mandatory),
        'observeMandatory',
      );
    });

    // The nearest workspace is the property type's; the rules are those of the document type around it.
    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (context) => {
      this.#context = context;
      this.requestUpdate();
    }).passContextAliasMatches();
  }

  #onChange(member: GroupsMember, event: Event) {
    if (!this.propertyUnique) {
      return;
    }

    const { value } = event.target as DocTypeRulesUserGroupInputElement;
    this.#context?.setProperty(this.propertyUnique, this.propertyAlias, {
      [member]: value.length ? value : undefined,
    });
    // There is no observable per property: the section is read again when rendering.
    this.requestUpdate();
  }

  #renderGroups(member: GroupsMember, mark: string, disabled = false) {
    const label = this.localize.term(`docTypeRules_${member}`);
    const section = this.propertyUnique ? this.#context?.getProperty(this.propertyUnique) : undefined;

    return html`<umb-property-layout
      data-mark=${mark}
      label=${label}
      description=${this.localize.term(`docTypeRules_${member}Description`)}>
      <div slot="editor">
        <doc-type-rules-user-group-input
          label=${label}
          .value=${(section?.[member] as string[] | undefined) ?? []}
          ?disabled=${disabled}
          @change=${(event: Event) => this.#onChange(member, event)}></doc-type-rules-user-group-input>
        ${disabled ? html`<doc-type-rules-not-available></doc-type-rules-not-available>` : nothing}
      </div>
    </umb-property-layout>`;
  }

  override render() {
    return html`<uui-box headline=${this.localize.term('docTypeRules_userGroupsHeadline')}>
      ${this.#renderGroups('hideForGroups', 'dtr-hide-for-groups', this._mandatory)}
      ${this.#renderGroups('readOnlyForGroups', 'dtr-read-only-for-groups')}
    </uui-box>`;
  }
}

export default DocTypeRulesPropertyGroupsEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-property-groups-editor': DocTypeRulesPropertyGroupsEditorElement;
  }
}
