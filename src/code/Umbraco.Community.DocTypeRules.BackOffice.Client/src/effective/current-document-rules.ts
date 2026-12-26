import type { EffectiveRules } from '../rules/types.js';
import type { EffectiveRulesLoader } from './effective-rules-loader.js';

/** What applies to the open document. */
export type CurrentRules = {
  /** `undefined` while the rules load, when loading failed and while there is no document. */
  rules: EffectiveRules | undefined;
  loadFailed: boolean;
};

/** Applies the rules to the workspace; `undefined` means there are none to apply. */
export type ApplyEffectiveRules = (rules: EffectiveRules | undefined) => void;

/**
 * Follows the document type of the open document: publishes its rules and runs the callbacks of the features that
 * apply them.
 */
export class CurrentDocumentRules {
  #loader: EffectiveRulesLoader;
  #publish: (state: CurrentRules) => void;
  #warn: (message: string, error?: unknown) => void;
  #callbacks = new Set<ApplyEffectiveRules>();
  #rules: EffectiveRules | undefined;
  /** Raised by every change, so that the answer for an earlier one is dropped. */
  #version = 0;

  constructor(
    loader: EffectiveRulesLoader,
    publish: (state: CurrentRules) => void,
    warn: (message: string, error?: unknown) => void,
  ) {
    this.#loader = loader;
    this.#publish = publish;
    this.#warn = warn;
  }

  /**
   * Call it on every change of the open document or its document type, with `undefined` while the type is not known.
   * The callbacks run at once, and again when the rules had to be loaded and arrived.
   */
  async show(documentType: string | undefined): Promise<void> {
    const version = ++this.#version;
    const known = documentType ? this.#loader.get(documentType) : undefined;
    this.#change(version, { rules: known, loadFailed: false });

    if (!documentType || known) {
      return;
    }

    await this.#loader.load([documentType]);

    if (version !== this.#version) {
      return;
    }

    const rules = this.#loader.get(documentType);

    if (rules) {
      this.#change(version, { rules, loadFailed: false });
    } else {
      this.#publish({ rules, loadFailed: true });
    }
  }

  /** Registers a callback, which runs immediately when there are rules. Returns what unregisters it. */
  onApply(callback: ApplyEffectiveRules): () => void {
    this.#callbacks.add(callback);

    if (this.#rules) {
      this.#run(callback);
    }

    return () => {
      this.#callbacks.delete(callback);
    };
  }

  /** The rules of any document type, for example an element type; `undefined` when they could not be loaded. */
  async forContentType(unique: string): Promise<EffectiveRules | undefined> {
    await this.#loader.load([unique]);
    return this.#loader.get(unique);
  }

  destroy(): void {
    this.#version++;
    this.#callbacks.clear();
    this.#loader.reset();
  }

  #change(version: number, state: CurrentRules): void {
    this.#rules = state.rules;
    this.#publish(state);

    for (const callback of [...this.#callbacks]) {
      // A callback can change the document: the newer change then runs them all.
      if (version === this.#version) {
        this.#run(callback);
      }
    }
  }

  #run(callback: ApplyEffectiveRules): void {
    try {
      callback(this.#rules);
    } catch (error) {
      this.#warn('Doctype Rules: applying the rules failed.', error);
    }
  }
}
