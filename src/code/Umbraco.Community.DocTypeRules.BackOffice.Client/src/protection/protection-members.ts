import type { RuleSection } from '../rules/rules-draft.js';

export type ProtectionMember = 'preventUnpublish' | 'preventDelete';

export const readProtection = (document: RuleSection | undefined): Record<ProtectionMember, boolean> => ({
  preventUnpublish: document?.preventUnpublish === true,
  preventDelete: document?.preventDelete === true,
});

// Off is `undefined`, so the member is removed and an empty section is not stored.
export const protectionChange = (member: ProtectionMember, on: boolean): RuleSection => ({ [member]: on || undefined });
