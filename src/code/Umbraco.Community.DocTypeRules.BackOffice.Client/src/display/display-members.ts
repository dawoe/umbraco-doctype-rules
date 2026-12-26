import type { RuleSection } from '../rules/rules-draft.js';

export type DisplayMember = 'hidePreview' | 'hideLinks';

export const readDisplay = (document: RuleSection | undefined): Record<DisplayMember, boolean> => ({
  hidePreview: document?.hidePreview === true,
  hideLinks: document?.hideLinks === true,
});

// Off is `undefined`, so the member is removed and an empty section is not stored.
export const displayChange = (member: DisplayMember, on: boolean): RuleSection => ({ [member]: on || undefined });
