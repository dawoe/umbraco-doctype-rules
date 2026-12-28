import { css, html, nothing, type TemplateResult } from '@umbraco-cms/backoffice/external/lit';
import type { RuleWarning } from '../types.js';

/** The warnings above the controls of a rules view. */
export function renderWarnings(warnings: RuleWarning[]): TemplateResult | typeof nothing {
  return warnings.length
    ? html`<ul data-mark="dtr-rule-warnings" role="status">
        ${warnings.map(
          (warning) => html`<li><uui-icon name="icon-alert" aria-hidden="true"></uui-icon>${warning.message}</li>`,
        )}
      </ul>`
    : nothing;
}

/** The styles of the warnings, for the `styles` of the view that renders them. */
export const warningStyles = css`
  [data-mark='dtr-rule-warnings'] {
    list-style: none;
    margin: 0 0 var(--uui-size-space-5);
    padding: var(--uui-size-space-3) var(--uui-size-space-4);
    border-left: 3px solid var(--uui-color-warning);
  }

  [data-mark='dtr-rule-warnings'] li {
    display: flex;
    align-items: baseline;
    gap: var(--uui-size-space-3);
  }

  [data-mark='dtr-rule-warnings'] uui-icon {
    flex: none;
    color: var(--uui-color-warning-standalone);
  }
`;
