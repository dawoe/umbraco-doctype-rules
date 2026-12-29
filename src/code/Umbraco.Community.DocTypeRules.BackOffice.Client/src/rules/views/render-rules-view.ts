import { css, html, type TemplateResult } from '@umbraco-cms/backoffice/external/lit';
import type { RulesViewState } from './rules-view-state.js';

/**
 * The frame both rules views share: the controls are rendered only when the rules can be edited. Every control brings
 * its own box, so the controls get none here; a text that stands in for them does.
 */
export function renderRulesView(
  term: (key: string) => string,
  state: RulesViewState,
  controls: () => TemplateResult,
): TemplateResult {
  const content: Record<RulesViewState, () => TemplateResult> = {
    ready: () => html`<div class="rule-sets">${controls()}</div>`,
    failed: () => html`<uui-box><p>${term('docTypeRules_loadFailed')}</p></uui-box>`,
    element: () => html`<uui-box><p>${term('docTypeRules_elementType')}</p></uui-box>`,
    loading: () => html`<uui-box
      ><uui-loader></uui-loader>
      <p>${term('docTypeRules_loading')}</p></uui-box
    >`,
  };

  return content[state]();
}

/**
 * The styles of the frame, for the `styles` of the view that renders it. Umbraco's extension slot has no box of its
 * own (`display: contents`), so the controls in it are laid out by `.rule-sets`.
 */
export const rulesViewStyles = css`
  :host {
    display: block;
    padding: var(--uui-size-layout-1);
  }

  .rule-sets {
    display: flex;
    flex-direction: column;
    gap: var(--uui-size-layout-1);
  }
`;
