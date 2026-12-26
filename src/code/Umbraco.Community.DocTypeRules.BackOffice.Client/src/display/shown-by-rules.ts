import type { EffectiveRules } from '../rules/types.js';

/** What a document type can take out of the content editor of its pages. */
export type DisplayRule = 'preview' | 'links';

const MEMBERS = { preview: 'hidePreview', links: 'hideLinks' } as const;

/**
 * Whether the content editor shows it. Not while the rules of the page's type are unknown, so that it never shows for a
 * moment on a page whose type hides it. When the rules could not be loaded it is shown: the rule only tidies the screen.
 */
export const shownByRules = (rule: DisplayRule, rules: EffectiveRules | undefined, loadFailed: boolean): boolean =>
  loadFailed || (rules !== undefined && rules.document?.[MEMBERS[rule]] !== true);
