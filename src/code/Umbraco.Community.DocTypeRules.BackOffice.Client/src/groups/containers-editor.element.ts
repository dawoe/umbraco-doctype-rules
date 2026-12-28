import { css, customElement, html, nothing, repeat, state } from '@umbraco-cms/backoffice/external/lit';
import { UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document-type';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { mergeObservables } from '@umbraco-cms/backoffice/observable-api';
import type { DocTypeRulesDocumentEditorElement } from '../rules/extension-types.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules/rules-workspace.context-token.js';
import '../rules/views/not-available.element.js';
import { containersList, type ContainerRow } from './containers-list.js';
import './user-group-input.element.js';
import { toggleUserGroup, type UserGroupChange } from './user-group-options.js';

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
  private _containers?: ContainerRow[];

  constructor() {
    super();

    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (context) => {
      this.#context = context;
      this.requestUpdate();
    });

    this.consumeContext(UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT, (workspace) => {
      this.observe(
        workspace &&
          // Umbraco keeps the workspace when another document type is opened: until that one has loaded, the
          // structure still has the previous one.
          mergeObservables([workspace.unique, workspace.structure.ownerContentType], ([unique, owner]) =>
            owner && owner.unique === unique ? containersList(owner) : undefined,
          ),
        (containers) => (this._containers = containers),
        'observeContainers',
      );
    });
  }

  #hiddenFor(containerId: string): string[] | undefined {
    return this.#context?.getContainer(containerId).hideForGroups as string[] | undefined;
  }

  #onChange(containerId: string, { alias, on }: UserGroupChange) {
    // On what is stored now, not on what the picker shows: the rules can be loaded again without a new render.
    this.#context?.setContainer(containerId, { hideForGroups: toggleUserGroup(this.#hiddenFor(containerId), alias, on) });
    // There is no observable per tab or group: the section is read again when rendering.
    this.requestUpdate();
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
        ${container.canHide
          ? nothing
          : html`<doc-type-rules-not-available
              reason="docTypeRules_notAvailableMandatoryContainer"></doc-type-rules-not-available>`}
      </div>
    </umb-property-layout>`;
  }

  #renderContainers() {
    if (!this._containers) {
      return nothing;
    }

    if (!this._containers.length) {
      return html`<p>${this.localize.term('docTypeRules_containersNone')}</p>`;
    }

    return repeat(
      this._containers,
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
