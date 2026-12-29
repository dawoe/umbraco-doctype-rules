import { css, customElement, html, nothing, repeat, state } from '@umbraco-cms/backoffice/external/lit';
import { UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document-type';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { mergeObservables } from '@umbraco-cms/backoffice/observable-api';
import type { DocTypeRulesDocumentEditorElement } from '../rules/extension-types.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules/rules-workspace.context-token.js';
import '../rules/views/not-available.element.js';
import { containersList, type ContainerRow, type ContainersOwner } from './containers-list.js';
import './user-group-input.element.js';
import { toggleUserGroup, type UserGroupChange } from './user-group-options.js';

const reasons = {
  mandatory: 'docTypeRules_notAvailableMandatoryContainer',
  mandatoryWhen: 'docTypeRules_notAvailableMandatoryWhenContainer',
};

/**
 * The tabs and groups of the document type on its Rules tab, each with the user groups it is hidden for. Those of
 * compositions are edited on the composition. It is shown on element types too, so it writes container rules only.
 * Hiding tidies the screen; nothing is enforced on the server.
 */
@customElement('doc-type-rules-containers-editor')
export class DocTypeRulesContainersEditorElement extends UmbLitElement implements DocTypeRulesDocumentEditorElement {
  #context?: typeof UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT.TYPE;

  /** `undefined` while the document type is not known. */
  @state()
  private _owner?: ContainersOwner;

  constructor() {
    super();

    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (context) => {
      this.#context = context;
      // There is no observable per section: the sections are read again when rendering. A "mandatory when" rule made in
      // the settings of a property counts here too.
      this.observe(context?.changed, () => this.requestUpdate(), 'observeChanged');
    });

    this.consumeContext(UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT, (workspace) => {
      this.observe(
        workspace &&
          // Umbraco keeps the workspace when another document type is opened: until that one has loaded, the
          // structure still has the previous one.
          mergeObservables([workspace.unique, workspace.structure.ownerContentType], ([unique, owner]) =>
            owner && owner.unique === unique ? owner : undefined,
          ),
        (owner) => (this._owner = owner),
        'observeOwner',
      );
    });
  }

  #hiddenFor(containerId: string): string[] | undefined {
    return this.#context?.getContainer(containerId).hideForGroups as string[] | undefined;
  }

  #onChange(containerId: string, { alias, on }: UserGroupChange) {
    // On what is stored now, not on what the picker shows: the rules can be loaded again without a new render.
    this.#context?.setContainer(containerId, { hideForGroups: toggleUserGroup(this.#hiddenFor(containerId), alias, on) });
  }

  #renderContainer(container: ContainerRow) {
    const name = container.name ? this.localize.string(container.name) : this.localize.term('docTypeRules_containerUnnamed');

    return html`<umb-property-layout
      class=${container.depth ? 'nested' : ''}
      data-mark=${`dtr-container:${container.id}`}
      label=${name}
      description=${this.localize.term('docTypeRules_hideForGroups')}>
      <div slot="editor">
        <doc-type-rules-user-group-input
          label=${`${this.localize.term('docTypeRules_hideForGroups')}: ${name}`}
          .value=${this.#hiddenFor(container.id) ?? []}
          ?disabled=${!container.canHide}
          @change=${(event: CustomEvent<UserGroupChange>) => this.#onChange(container.id, event.detail)}></doc-type-rules-user-group-input>
        ${container.hideBlock
          ? html`<doc-type-rules-not-available reason=${reasons[container.hideBlock]}></doc-type-rules-not-available>`
          : nothing}
      </div>
    </umb-property-layout>`;
  }

  #renderContainers() {
    if (!this._owner) {
      return nothing;
    }

    const containers = containersList(this._owner, (unique) => this.#context?.getProperty(unique));

    if (!containers.length) {
      return html`<p>${this.localize.term('docTypeRules_containersNone')}</p>`;
    }

    return repeat(
      containers,
      (container) => container.id,
      (container) => this.#renderContainer(container),
    );
  }

  override render() {
    return html`<uui-box headline=${this.localize.term('docTypeRules_containersHeadline')}>
      <p>${this.localize.term('docTypeRules_hideForGroupsDescription')}</p>
      ${this.#renderContainers()}
    </uui-box>`;
  }

  static override styles = css`
    .nested {
      padding-inline-start: var(--uui-size-layout-1);
    }
  `;
}

export default DocTypeRulesContainersEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-containers-editor': DocTypeRulesContainersEditorElement;
  }
}
