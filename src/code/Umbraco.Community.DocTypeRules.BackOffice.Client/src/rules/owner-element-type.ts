import { mergeObservables, type Observable } from '@umbraco-cms/backoffice/observable-api';

/** What is needed of a document type workspace to know whether its document type is an element type. */
export interface ElementTypeWorkspace {
  unique: Observable<string | null | undefined>;
  structure: { ownerContentType: Observable<{ unique: string; isElement: boolean } | undefined> };
}

/**
 * Whether the document type the workspace is on is an element type, `undefined` while that is not known. Use it instead
 * of the workspace's `isElement`: Umbraco keeps the workspace when another document type is opened, and until that one
 * has loaded, `isElement` still has the answer of the previous one.
 */
export function observeOwnerIsElement(workspace: ElementTypeWorkspace): Observable<boolean | undefined> {
  return mergeObservables([workspace.unique, workspace.structure.ownerContentType], ([unique, owner]) =>
    owner && owner.unique === unique ? owner.isElement : undefined,
  );
}
