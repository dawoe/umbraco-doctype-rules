import type { CreationMode } from '../api/types.gen.js';
import type { RuleSection } from '../rules/rules-draft.js';

export type { CreationMode };

export interface CreationValue {
  /** `undefined` without a restriction. */
  mode: CreationMode | undefined;
  boundaryTypes: string[];
}

export const CREATION_MODES: CreationMode[] = ['onceInCms', 'onceUnderParent', 'onceUnderAncestor'];

export const readCreation = (document: RuleSection | undefined): CreationValue => {
  const creation = document?.creation as { mode?: unknown; boundaryTypes?: unknown } | null | undefined;
  const mode = CREATION_MODES.find((known) => known === creation?.mode);
  const types = mode === 'onceUnderAncestor' ? creation?.boundaryTypes : undefined;

  return { mode, boundaryTypes: Array.isArray(types) ? types.filter((type) => typeof type === 'string') : [] };
};

// Without a restriction the member is `undefined`, so it is removed and an empty section is not stored.
export const creationChange = ({ mode, boundaryTypes }: CreationValue): RuleSection => ({
  creation: mode && (mode === 'onceUnderAncestor' ? { mode, boundaryTypes } : { mode }),
});
