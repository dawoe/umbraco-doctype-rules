import type { DocTypeRulesPropertyEditorElement } from '../extension-types.js';

export type RulesViewState = 'loading' | 'ready' | 'failed' | 'element';

/** What a rules view shows: controls may only be rendered when the rules can be edited. */
export function rulesViewState(
  ready: boolean,
  loadFailed: boolean,
  isElement = false,
  hasElementTypeControls = false,
): RulesViewState {
  if (isElement && !hasElementTypeControls) {
    return 'element';
  }

  if (loadFailed) {
    return 'failed';
  }

  return ready ? 'ready' : 'loading';
}

/** Which property a property control works on. */
export interface PropertyIdentity {
  propertyUnique: string;
  propertyAlias: string;
}

export function propertyIdentity(data: { unique: string; alias: string } | undefined): PropertyIdentity | undefined {
  return data && { propertyUnique: data.unique, propertyAlias: data.alias };
}

export function applyPropertyIdentity(element: DocTypeRulesPropertyEditorElement, identity: PropertyIdentity): void {
  Object.assign(element, identity);

  for (const [name, value] of Object.entries(identity)) {
    element.setAttribute(name, value);
  }
}
