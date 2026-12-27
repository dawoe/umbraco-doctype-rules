import type { EffectiveRules } from '../rules/types.js';
import type { EffectiveRulesTarget } from './effective-rules-target.js';

/** What applies to the open document. */
export type CurrentRules = {
  /** `undefined` while the rules load, when loading failed and while there is no document. */
  rules: EffectiveRules | undefined;
  loadFailed: boolean;
};

/**
 * Applies the rules to the target; `undefined` means there are none to apply, and then a feature takes away what it
 * applied before: `target.applier.set(feature, [])`. The first argument is public contract, the target is internal.
 */
export type ApplyEffectiveRules = (rules: EffectiveRules | undefined, target: EffectiveRulesTarget) => void;

/**
 * The document type of the document the workspace is on; `undefined` while it is not known. Umbraco keeps the workspace
 * when another document is opened, so data only counts when it belongs to that document. The structure knows the type
 * before the data is there. Umbraco clears both in a reset, so without data the structure's type is that of the document
 * being opened; if a late load of the previous one set it, the data corrects it.
 */
export function documentTypeOf(
  unique: string | null | undefined,
  data: { unique: string; documentType: { unique: string } } | undefined,
  ownerContentType: { unique: string } | undefined,
): string | undefined {
  if (!data) {
    return ownerContentType?.unique;
  }

  return data.unique === unique ? data.documentType.unique : undefined;
}

/** What `CurrentDocumentRules` needs of a loader; `EffectiveRulesLoader` has it. */
export interface EffectiveRulesSource {
  get(unique: string): EffectiveRules | undefined;
  /** Never rejects; what could not be loaded is still missing afterwards. */
  load(uniques: string[]): Promise<void>;
  reset(): void;
}

/**
 * Follows the document type of the open document: publishes its rules and runs the callbacks of the features that
 * apply them. The properties of the target stay away while the rules load, so that a hidden one never flashes.
 */
export class CurrentDocumentRules {
  #source: EffectiveRulesSource;
  #publish: (state: CurrentRules) => void;
  #warn: (message: string, error?: unknown) => void;
  #callbacks = new Set<ApplyEffectiveRules>();
  #target: EffectiveRulesTarget | undefined;
  #rules: EffectiveRules | undefined;
  #loading = false;
  #destroyed = false;
  /** Raised by every change, so that the answer for an earlier one is dropped. */
  #version = 0;

  constructor(
    source: EffectiveRulesSource,
    publish: (state: CurrentRules) => void,
    warn: (message: string, error?: unknown) => void,
  ) {
    this.#source = source;
    this.#publish = publish;
    this.#warn = warn;
  }

  /**
   * Where the callbacks apply the rules; without a target none runs. One target per workspace, not per document: it
   * must live as long as its guards. Before the workspace goes, call `show(undefined)`, so that the callbacks can clean up.
   */
  useTarget(target: EffectiveRulesTarget | undefined): void {
    if (this.#destroyed) {
      return;
    }

    this.#target?.applier.destroy();
    this.#target = target;

    if (this.#loading) {
      target?.applier.hold();
    } else if (this.#rules) {
      target?.applier.useRules(this.#rules);
      this.#runAll(this.#version);
    }
  }

  /**
   * Call it on every change of the open document or its document type, with `undefined` while the type is not known.
   * The callbacks run at once, and again when the rules had to be loaded and arrived.
   */
  async show(documentType: string | undefined): Promise<void> {
    if (this.#destroyed) {
      return;
    }

    const version = ++this.#version;
    const known = documentType ? this.#source.get(documentType) : undefined;
    this.#loading = !!documentType && !known;

    if (this.#loading) {
      // Before the callbacks take away what they hid. `release` first: a wait that reached its limit starts again.
      this.#target?.applier.release();
      this.#target?.applier.hold();
    }

    this.#change(version, known);

    if (!documentType || known) {
      return;
    }

    await this.#source.load([documentType]);

    if (version !== this.#version) {
      return;
    }

    this.#loading = false;
    const rules = this.#source.get(documentType);

    if (rules) {
      this.#change(version, rules);
    } else {
      this.#target?.applier.release();
      this.#publish({ rules, loadFailed: true });
    }
  }

  /** Registers a callback, which runs immediately when there are rules and a target. Returns what unregisters it. */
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
    await this.#source.load([unique]);
    return this.#source.get(unique);
  }

  /** Ends everything: there are no rules any more, and what comes later is ignored. */
  destroy(): void {
    this.#destroyed = true;
    this.#version++;
    this.#callbacks.clear();
    this.#target?.applier.destroy();
    this.#target = undefined;
    this.#source.reset();
    this.#rules = undefined;
    this.#publish({ rules: undefined, loadFailed: false });
  }

  #change(version: number, rules: EffectiveRules | undefined): void {
    this.#rules = rules;
    this.#target?.applier.useRules(rules);
    this.#publish({ rules, loadFailed: false });
    this.#runAll(version);
  }

  /** Runs the callbacks, and ends the wait after them unless the rules still have to come. */
  #runAll(version: number): void {
    for (const callback of [...this.#callbacks]) {
      // A callback can change the document: the newer change then runs them all.
      if (version === this.#version) {
        this.#run(callback);
      }
    }

    if (version === this.#version && !this.#loading) {
      this.#target?.applier.release();
    }
  }

  #run(callback: ApplyEffectiveRules): void {
    if (!this.#target) {
      return;
    }

    try {
      callback(this.#rules, this.#target);
    } catch (error) {
      this.#warn('Doctype Rules: applying the rules failed.', error);
    }
  }
}
