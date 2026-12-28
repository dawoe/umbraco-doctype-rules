import { createObservablePart, type Observable } from '@umbraco-cms/backoffice/observable-api';

/**
 * Whether the property whose settings are open is mandatory, as the switch stands now; `undefined` while the settings
 * load.
 */
export function observePropertyMandatory(workspace: {
  /** The `data` of `UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT`. */
  data: Observable<{ validation?: { mandatory: boolean } } | undefined>;
}): Observable<boolean | undefined> {
  return createObservablePart(workspace.data, (data) => data && !!data.validation?.mandatory);
}
