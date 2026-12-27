// Stands in for Umbraco's condition base class in tests: Umbraco's own needs a browser.
export const stub = (contexts: Map<unknown, unknown>, passed: unknown[] = [], registry: unknown = undefined) => ({
  umbExtensionsRegistry: registry,
  UmbConditionBase: class {
    permitted = false;
    config: unknown;

    constructor(_host?: unknown, args?: { config?: unknown }) {
      this.config = args?.config;
    }

    destroy() {}

    consumeContext(token: unknown, callback: (context: unknown) => void) {
      callback(contexts.get(token));
      return { passContextAliasMatches: () => passed.push(token) };
    }

    observe(source: { subscribe(callback: (value: unknown) => void): unknown } | undefined, callback: (value: unknown) => void) {
      if (source) {
        source.subscribe(callback);
      } else {
        callback(undefined);
      }
    }
  },
});
