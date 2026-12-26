import { DOCTYPE_RULES_ICON } from '../icons/icon-names.js';

const workspaceAlias = (match: string) => ({ alias: 'Umb.Condition.WorkspaceAlias' as const, match });

// The property settings are the same for document, media and member types.
const documentTypePropertyConditions = () => [
  workspaceAlias('Umb.Workspace.PropertyType'),
  { alias: 'DocTypeRules.Condition.InDocumentType' as const },
];

export const manifests: Array<UmbExtensionManifest> = [
  {
    type: 'condition',
    alias: 'DocTypeRules.Condition.NotElementType',
    name: 'Doctype Rules Not Element Type Condition',
    api: () => import('./conditions/not-element-type.condition.js'),
  },
  {
    type: 'condition',
    alias: 'DocTypeRules.Condition.InDocumentType',
    name: 'Doctype Rules In Document Type Condition',
    api: () => import('./conditions/in-document-type.condition.js'),
  },
  {
    type: 'workspaceView',
    alias: 'DocTypeRules.WorkspaceView.DocumentType.Rules',
    name: 'Doctype Rules Document Type Rules View',
    element: () => import('./views/document-rules-view.element.js'),
    weight: 500,
    meta: { label: '#docTypeRules_rulesTab', pathname: 'rules', icon: DOCTYPE_RULES_ICON },
    conditions: [workspaceAlias('Umb.Workspace.DocumentType'), { alias: 'DocTypeRules.Condition.NotElementType' }],
  },
  {
    type: 'workspaceView',
    alias: 'DocTypeRules.WorkspaceView.PropertyType.Rules',
    name: 'Doctype Rules Property Rules View',
    element: () => import('./views/property-rules-view.element.js'),
    weight: 500,
    meta: { label: '#docTypeRules_propertyRulesTab', pathname: 'rules', icon: DOCTYPE_RULES_ICON },
    conditions: documentTypePropertyConditions(),
  },
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.PropertyType',
    name: 'Doctype Rules Property Edit Context',
    api: () => import('./property-rules-edit.context.js'),
    conditions: documentTypePropertyConditions(),
  },
  {
    type: 'workspaceContext',
    alias: 'DocTypeRules.WorkspaceContext.DocumentType',
    name: 'Doctype Rules Document Type Workspace Context',
    api: () => import('./rules-workspace.context.js'),
    conditions: [
      {
        alias: 'Umb.Condition.WorkspaceAlias',
        match: 'Umb.Workspace.DocumentType',
      },
    ],
  },
];
