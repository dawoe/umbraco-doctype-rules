import { mergeObservables, type Observable } from '@umbraco-cms/backoffice/observable-api';
import type { ManifestDocTypeRulesDocumentEditor } from './extension-types.js';

/** What is needed of the extension registry to follow the document controls. */
export interface DocumentControlRegistry {
  byType(type: 'docTypeRulesDocumentEditor'): Observable<ManifestDocTypeRulesDocumentEditor[]>;
}

/** Whether a document control is also shown for element types. */
export function isForElementTypes(manifest: ManifestDocTypeRulesDocumentEditor): boolean {
  return manifest.meta?.forElementTypes === true;
}

/** Whether any registered document control is for element types. */
export function observeHasElementTypeControls(registry: DocumentControlRegistry): Observable<boolean> {
  return mergeObservables([registry.byType('docTypeRulesDocumentEditor')], ([controls]) =>
    controls.some(isForElementTypes),
  );
}
