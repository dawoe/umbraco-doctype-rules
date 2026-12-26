import { describe, expect, it } from 'vitest';
import type { ManifestDocTypeRulesDocumentEditor, ManifestDocTypeRulesPropertyEditor } from './extension-types.js';
import { manifests } from './manifests.js';

// Checked by the type check of the build: features register their controls like this.
const controls: UmbExtensionManifest[] = [
  {
    type: 'docTypeRulesDocumentEditor',
    alias: 'DocTypeRules.Test.Document',
    name: 'Test',
    element: () => Promise.resolve({ default: class extends HTMLElement {} }),
  } satisfies ManifestDocTypeRulesDocumentEditor,
  {
    type: 'docTypeRulesPropertyEditor',
    alias: 'DocTypeRules.Test.Property',
    name: 'Test',
    weight: 10,
    element: () => Promise.resolve({ default: class extends HTMLElement {} }),
  } satisfies ManifestDocTypeRulesPropertyEditor,
];

const byAlias = (alias: string) => manifests.find((manifest) => manifest.alias === alias);
const workspace = (match: string) => ({ alias: 'Umb.Condition.WorkspaceAlias', match });

describe('rules manifests', () => {
  it('accepts the two extension types', () => {
    expect(controls).toHaveLength(2);
  });

  it('adds the Rules view to the document type workspace, after Settings, not for element types', () => {
    expect(byAlias('DocTypeRules.WorkspaceView.DocumentType.Rules')).toMatchObject({
      type: 'workspaceView',
      weight: 500,
      meta: { label: '#docTypeRules_rulesTab', pathname: 'rules', icon: 'icon-doctype-rules' },
      conditions: [workspace('Umb.Workspace.DocumentType'), { alias: 'DocTypeRules.Condition.NotElementType' }],
    });
  });

  it('adds the Rules view to the property settings of document types only', () => {
    expect(byAlias('DocTypeRules.WorkspaceView.PropertyType.Rules')).toMatchObject({
      type: 'workspaceView',
      weight: 500,
      meta: { label: '#docTypeRules_propertyRulesTab', pathname: 'rules', icon: 'icon-doctype-rules' },
      conditions: [workspace('Umb.Workspace.PropertyType'), { alias: 'DocTypeRules.Condition.InDocumentType' }],
    });
  });

  it('follows the property settings of a document type to discard cancelled rule edits', () => {
    expect(byAlias('DocTypeRules.WorkspaceContext.PropertyType')).toMatchObject({
      type: 'workspaceContext',
      conditions: [workspace('Umb.Workspace.PropertyType'), { alias: 'DocTypeRules.Condition.InDocumentType' }],
    });
  });

  it.each(['DocTypeRules.Condition.NotElementType', 'DocTypeRules.Condition.InDocumentType'])('registers %s', (alias) => {
    expect(byAlias(alias)).toMatchObject({ type: 'condition' });
  });
});
