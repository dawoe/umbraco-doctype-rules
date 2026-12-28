import type { ManifestElement, ManifestWithDynamicConditions } from '@umbraco-cms/backoffice/extension-api';

/**
 * A control on the Rules tab of a document type. It gets no properties: it consumes the rules context
 * (`UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT`, alias `DocTypeRules.WorkspaceContext`), observes `document` and writes its
 * members with `setDocument`. The document type's Save button stores them; a control has no save button of its own.
 */
export type DocTypeRulesDocumentEditorElement = HTMLElement;

/**
 * A control on the Rules tab of the property settings. It consumes the same context as a document control and reads and
 * writes its members with `getProperty(propertyUnique)` and `setProperty(propertyUnique, propertyAlias, members)`.
 * There is no observable per property: read when the element is connected, and again after writing. A control that
 * depends on what another one stores observes `changed` and reads again. It keeps no rules of its own, so closing the
 * property settings without Submit discards what it wrote.
 */
export interface DocTypeRulesPropertyEditorElement extends HTMLElement {
  /** The key of the property; a client key while the property is not saved. Also set as attribute. */
  propertyUnique?: string;
  /** The alias of the property, empty while it has none. Pass it on to `setProperty`. Also set as attribute. */
  propertyAlias?: string;
}

export interface ManifestDocTypeRulesDocumentEditor
  extends ManifestElement<DocTypeRulesDocumentEditorElement>,
    ManifestWithDynamicConditions<UmbExtensionConditionConfig> {
  type: 'docTypeRulesDocumentEditor';
  meta?: {
    /**
     * Also show the control on the Rules tab of an element type. Such a control must not write document rules there: an
     * element type has none.
     */
    forElementTypes?: boolean;
  };
}

export interface ManifestDocTypeRulesPropertyEditor
  extends ManifestElement<DocTypeRulesPropertyEditorElement>,
    ManifestWithDynamicConditions<UmbExtensionConditionConfig> {
  type: 'docTypeRulesPropertyEditor';
}

declare global {
  interface UmbExtensionManifestMap {
    docTypeRulesDocumentEditor: ManifestDocTypeRulesDocumentEditor;
    docTypeRulesPropertyEditor: ManifestDocTypeRulesPropertyEditor;
  }
}
