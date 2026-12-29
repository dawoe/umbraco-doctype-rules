import type { UmbContextMinimal } from '@umbraco-cms/backoffice/context-api';
import { UmbContextToken } from '@umbraco-cms/backoffice/context-api';
import type { Observable } from '@umbraco-cms/backoffice/observable-api';

/** What a property on the screen asks of the page or the block it is on. */
export interface DocTypeRulesMandatoryWhenContext extends UmbContextMinimal {
  /**
   * Whether the property is mandatory now by its "mandatory when" condition; emits at once and on every change.
   * `datasetUnique` is that of the property's data set, `culture` the property's own language.
   */
  mandatory(datasetUnique: string | null | undefined, alias: string, culture: string | null): Observable<boolean>;
}

/** One token for the page and the block, so that a property finds the nearest of them. */
export const UMB_DOCTYPE_MANDATORY_WHEN_CONTEXT = new UmbContextToken<DocTypeRulesMandatoryWhenContext>(
  'DocTypeRules.MandatoryWhenContext',
);
