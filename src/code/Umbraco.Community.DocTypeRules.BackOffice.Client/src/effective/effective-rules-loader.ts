import type { EffectiveRules } from '../rules/types.js';

/** Requests the effective rules of document types. Gives `undefined` when it failed, and never rejects. */
export type RequestEffectiveRules = (uniques: string[]) => Promise<EffectiveRules[] | undefined>;

/**
 * Effective rules per document type, requested once. It keeps them as long as it lives and no longer: rules can be
 * changed in the Settings section at any time, and the loader of a newly opened workspace asks for them again.
 */
export class EffectiveRulesLoader {
  #request: RequestEffectiveRules;
  #warn: (message: string) => void;
  #rules = new Map<string, EffectiveRules>();
  #pending = new Map<string, Promise<void>>();

  constructor(request: RequestEffectiveRules, warn: (message: string) => void) {
    this.#request = request;
    this.#warn = warn;
  }

  /**
   * Requests, in one call, the document types that are neither here nor on their way, and resolves when all of them
   * have been answered. After a failure they are still missing, so a later call asks again.
   */
  async load(uniques: string[]): Promise<void> {
    const missing = [...new Set(uniques)].filter((unique) => !this.#rules.has(unique) && !this.#pending.has(unique));

    if (missing.length > 0) {
      const request = this.#fetch(missing);
      missing.forEach((unique) => this.#pending.set(unique, request));
    }

    await Promise.all(uniques.map((unique) => this.#pending.get(unique)));
  }

  get(unique: string): EffectiveRules | undefined {
    return this.#rules.get(unique);
  }

  /** Forgets everything, including the answers that are still on their way. */
  reset(): void {
    this.#rules = new Map();
    this.#pending = new Map();
  }

  async #fetch(uniques: string[]): Promise<void> {
    // The maps of now: after a reset, a late answer goes into the discarded ones.
    const rules = this.#rules;
    const pending = this.#pending;
    const items = await this.#request(uniques);

    uniques.forEach((unique) => pending.delete(unique));

    if (!items) {
      this.#warn('Doctype Rules: the rules could not be loaded, so none are applied.');
      return;
    }

    // The server leaves out document types it does not know: they have no rules.
    uniques.forEach((unique) => rules.set(unique, { documentTypeKey: unique, document: {}, properties: {}, containers: {} }));
    items.forEach((item) => rules.set(item.documentTypeKey, item));
  }
}
