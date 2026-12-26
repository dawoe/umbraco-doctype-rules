import { html, type TemplateResult } from '@umbraco-cms/backoffice/external/lit';
import type { RulesViewState } from './rules-view-state.js';

/** The frame both rules views share: the controls are rendered only when the rules can be edited. */
export function renderRulesView(
  term: (key: string) => string,
  headline: string,
  state: RulesViewState,
  controls: () => TemplateResult,
): TemplateResult {
  const content: Record<RulesViewState, () => TemplateResult> = {
    ready: controls,
    failed: () => html`<p>${term('docTypeRules_loadFailed')}</p>`,
    element: () => html`<p>${term('docTypeRules_elementType')}</p>`,
    loading: () => html`<uui-loader></uui-loader>
      <p>${term('docTypeRules_loading')}</p>`,
  };

  return html`<uui-box headline=${term(headline)}>${content[state]()}</uui-box>`;
}
