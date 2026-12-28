import { css, customElement, html, property, repeat, state } from '@umbraco-cms/backoffice/external/lit';
import type { UUIBooleanInputEvent } from '@umbraco-cms/backoffice/external/uui';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import type { UserGroup } from '../rules/rules.api.js';
import { toggleUserGroup, userGroupOptions, type UserGroupOption } from './user-group-options.js';
import { sharedUserGroups } from './user-groups.js';

/**
 * A checkbox for every user group, to choose the groups a rule applies to. Fires `change` when the selection changes;
 * `value` holds the chosen aliases.
 */
@customElement('doc-type-rules-user-group-input')
export class DocTypeRulesUserGroupInputElement extends UmbLitElement {
  @property({ attribute: false })
  value: string[] = [];

  @property()
  label = '';

  @property({ type: Boolean })
  disabled = false;

  @state()
  private _groups?: UserGroup[];

  @state()
  private _failed = false;

  constructor() {
    super();

    void this.#load();
  }

  async #load() {
    this._groups = await sharedUserGroups(this).get();
    this._failed = !this._groups;
  }

  #options(): UserGroupOption[] {
    // Without the groups no alias can be called unknown.
    return this._failed
      ? userGroupOptions([], this.value, (alias) => alias)
      : userGroupOptions(this._groups ?? [], this.value, (alias) => this.localize.term('docTypeRules_userGroupUnknown', alias));
  }

  #onChange(alias: string, event: UUIBooleanInputEvent) {
    // Only this element's own change event leaves it.
    event.stopPropagation();

    this.value = toggleUserGroup(this.value, alias, event.target.checked) ?? [];
    this.dispatchEvent(new Event('change', { bubbles: true, composed: true }));
  }

  override render() {
    if (!this._groups && !this._failed) {
      return html`<uui-loader></uui-loader>`;
    }

    return html`<div role="group" aria-label=${this.label}>
        ${repeat(
          this.#options(),
          (option) => option.alias,
          (option) =>
            html`<uui-checkbox
              data-mark=${`dtr-user-group:${option.alias}`}
              label=${option.label}
              .checked=${option.selected}
              ?disabled=${this.disabled}
              @change=${(event: UUIBooleanInputEvent) => this.#onChange(option.alias, event)}></uui-checkbox>`,
        )}
      </div>
      ${this._failed ? html`<p>${this.localize.term('docTypeRules_userGroupsLoadFailed')}</p>` : ''}`;
  }

  static override styles = css`
    div {
      display: flex;
      flex-direction: column;
    }
  `;
}

export default DocTypeRulesUserGroupInputElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-user-group-input': DocTypeRulesUserGroupInputElement;
  }
}
