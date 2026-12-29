import { customElement, html, nothing, property, state } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/property-type';
import { hasMandatoryWhen } from '../rules/can-hide.js';
import type { DocTypeRulesPropertyEditorElement } from '../rules/extension-types.js';
import { observePropertyMandatory } from '../rules/property-mandatory.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules/rules-workspace.context-token.js';
import '../rules/views/not-available.element.js';
import './user-group-input.element.js';
import { toggleUserGroup, type UserGroupChange } from './user-group-options.js';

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
      // There is no observable per property: the section is read again when rendering. A "mandatory when" rule made in
      // another box counts here too.
      this.observe(context?.changed, () => this.requestUpdate(), 'observeChanged');
    }).passContextAliasMatches();
  }

  #section(): Record<string, unknown> | undefined {
    return this.propertyUnique ? this.#context?.getProperty(this.propertyUnique) : undefined;
  }

  #groups(member: GroupsMember): string[] | undefined {
    return this.#section()?.[member] as string[] | undefined;
  }

  /** The localization key of why the property cannot be hidden; `undefined` when it can. */
  #hideBlock(): string | undefined {
    if (this._mandatory) {
      return 'docTypeRules_notAvailableMandatory';
    }

    return hasMandatoryWhen(this.#section()) ? 'docTypeRules_notAvailableMandatoryWhen' : undefined;
  }

  #onChange(member: GroupsMember, { alias, on }: UserGroupChange) {
    if (!this.propertyUnique) {
      return;
    }

    // On what is stored now, not on what the picker shows: the rules can be loaded again without a new render.
    this.#context?.setProperty(this.propertyUnique, this.propertyAlias, {
      [member]: toggleUserGroup(this.#groups(member), alias, on),
    });
  }

  #renderGroups(member: GroupsMember, mark: string, notAvailable?: string) {
    const label = this.localize.term(`docTypeRules_${member}`);

    return html`<umb-property-layout
      data-mark=${mark}
      label=${label}
      description=${this.localize.term(`docTypeRules_${member}Description`)}>
      <div slot="editor">
        <doc-type-rules-user-group-input
          label=${label}
          .value=${this.#groups(member) ?? []}
          ?disabled=${!!notAvailable}
          @change=${(event: CustomEvent<UserGroupChange>) => this.#onChange(member, event.detail)}></doc-type-rules-user-group-input>
        ${notAvailable
          ? html`<doc-type-rules-not-available reason=${notAvailable}></doc-type-rules-not-available>`
          : nothing}
      </div>
    </umb-property-layout>`;
  }

  override render() {
    return html`<uui-box headline=${this.localize.term('docTypeRules_userGroupsHeadline')}>
      ${this.#renderGroups('hideForGroups', 'dtr-hide-for-groups', this.#hideBlock())}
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
