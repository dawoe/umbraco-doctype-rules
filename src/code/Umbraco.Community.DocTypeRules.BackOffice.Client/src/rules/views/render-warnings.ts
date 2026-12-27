import { html, nothing, type TemplateResult } from '@umbraco-cms/backoffice/external/lit';
import type { RuleWarning } from '../types.js';

/** The warnings above the controls of a rules view. */
export function renderWarnings(warnings: RuleWarning[]): TemplateResult | typeof nothing {
  return warnings.length
    ? html`<ul data-mark="dtr-rule-warnings">
        ${warnings.map((warning) => html`<li>${warning.message}</li>`)}
      </ul>`
    : nothing;
}
