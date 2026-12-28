import type { EffectiveRules } from '../rules/types.js';
import type { EffectiveRulesSource } from './current-document-rules.js';

/** Lets `CurrentDocumentRules` load through the page's context, which owns the cache. */
export class ContentTypeRulesSource implements EffectiveRulesSource {
  #forContentType: (unique: string) => Promise<EffectiveRules | undefined>;
  #rules = new Map<string, EffectiveRules>();

  constructor(forContentType: (unique: string) => Promise<EffectiveRules | undefined>) {
    this.#forContentType = forContentType;
  }

  get(unique: string): EffectiveRules | undefined {
    return this.#rules.get(unique);
  }

  async load(uniques: string[]): Promise<void> {
    // The map of now: after a reset, a late answer goes into the discarded one.
    const rules = this.#rules;

    await Promise.all(
      uniques
        .filter((unique) => !rules.has(unique))
        .map(async (unique) => {
          const answer = await this.#forContentType(unique);

          if (answer) {
            rules.set(unique, answer);
          }
        }),
    );
  }

  reset(): void {
    this.#rules = new Map();
  }
}
