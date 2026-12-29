import type { Observable } from '@umbraco-cms/backoffice/observable-api';
import { DocTypeRulesMandatoryWhenPropertyContext } from './mandatory-when-property.context.js';

const ALIAS = 'DocTypeRules.PropertyContext.MandatoryWhen';

/** What this needs of Umbraco's extension registry. */
type PropertyEditorUiRegistry = {
  byType(type: 'propertyEditorUi'): Observable<Array<{ alias: string }>>;
  register(manifest: UmbExtensionManifest): void;
  unregister(alias: string): void;
};

/**
 * Registers the property context for every property editor. Umbraco's manifest names the editors and knows no "all",
 * so it is registered again when an editor is added or removed.
 */
export function registerForPropertyEditorUis(registry: PropertyEditorUiRegistry): void {
  let registered: string | undefined;
  let aliases: string[] = [];

  const register = () => {
    const wanted = JSON.stringify(aliases);

    if (wanted === registered) {
      return;
    }

    registered = wanted;
    registry.unregister(ALIAS);
    registry.register({
      type: 'propertyContext',
      alias: ALIAS,
      name: 'Doctype Rules Mandatory When Property Context',
      // The class itself, never an import: with a lazy one the marker appears after the property.
      api: DocTypeRulesMandatoryWhenPropertyContext,
      forPropertyEditorUis: aliases,
      meta: {},
    });
  };

  let isSubscribing = true;
  registry.byType('propertyEditorUi').subscribe((uis) => {
    aliases = uis.map(({ alias }) => alias).sort();

    if (!isSubscribing) {
      // Not inside the registry's own emission: who subscribed later would hear the older list last.
      queueMicrotask(register);
    }
  });
  isSubscribing = false;
  register();
}
