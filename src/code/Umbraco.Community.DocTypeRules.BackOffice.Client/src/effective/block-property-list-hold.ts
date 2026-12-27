import type { Observable } from '@umbraco-cms/backoffice/observable-api';

/** What the hold needs of Umbraco's view guard. */
export interface GuardLike {
  addRule(rule: { unique: string; permitted: boolean }): unknown;
  removeRule(unique: string): void;
}

type ContentTypeLike = {
  unique: string;
  properties: ReadonlyArray<{ unique: string; description?: string | null }>;
};

/** What the hold needs of Umbraco's structure manager. */
export interface StructureLike {
  readonly contentTypes: Observable<ReadonlyArray<ContentTypeLike>>;
  whenLoaded(): Promise<unknown>;
  getContentTypes(): ReadonlyArray<ContentTypeLike>;
  updateProperty(
    contentTypeUnique: string,
    propertyUnique: string,
    change: { description?: string | null },
  ): Promise<void>;
}

/**
 * Keeps Umbraco's block property list at one copy per property.
 *
 * The list (`block-workspace-view-edit-properties.element.ts`) adds a property again every time it goes over the
 * structure, and a denying rule takes away one copy. An element type with a composition makes it do so twice, and then
 * a rule no longer hides the property. While everything is denied the list adds nothing, so everything is denied until
 * the structure is complete. It has no time limit: let go before that, the list goes wrong again.
 */
export class BlockPropertyListHold {
  static readonly unique = 'DocTypeRules.BlockStructure';

  #guard: GuardLike;
  #structure: StructureLike;
  #defer: (run: () => void) => void;
  #subscription: { unsubscribe(): void } | undefined;
  #repairing = false;
  #destroyed = false;

  constructor(
    part: { propertyViewGuard: GuardLike; structure: StructureLike },
    defer: (run: () => void) => void = (run) => void setTimeout(run),
  ) {
    this.#guard = part.propertyViewGuard;
    this.#structure = part.structure;
    this.#defer = defer;
  }

  /** Call it before Umbraco's list runs for the first time, so in the callback that gives the block workspace. */
  start(): void {
    this.#hold();

    const settled = () => this.#releaseLater(() => this.#watch());
    this.#structure.whenLoaded().then(settled, settled);
  }

  /** Call it before the guard is destroyed: Umbraco's throws when it is used after that. */
  destroy(): void {
    this.#destroyed = true;
    this.#subscription?.unsubscribe();
    this.#guard.removeRule(BlockPropertyListHold.unique);
  }

  #hold(): void {
    this.#guard.addRule({ unique: BlockPropertyListHold.unique, permitted: false });
  }

  /** One task later: the list runs in the same task as the change of the structure, or in the microtasks after it. */
  #releaseLater(then: () => void): void {
    if (this.#destroyed) {
      return;
    }

    this.#defer(() => {
      if (!this.#destroyed) {
        this.#guard.removeRule(BlockPropertyListHold.unique);
        then();
      }
    });
  }

  #watch(): void {
    let isCurrent = true;
    this.#subscription = this.#structure.contentTypes.subscribe(() => {
      // The first call is the structure as it is; the changes of a repair are its own.
      if (!isCurrent && !this.#repairing) {
        void this.#repair();
      }
    });
    isCurrent = false;
  }

  /**
   * The structure changed, so the list has added copies, or is about to. Every change under a denying rule makes it
   * take one away. The change is in the memory of this block only and is undone at once.
   */
  async #repair(): Promise<void> {
    this.#repairing = true;
    this.#hold();

    try {
      for (const { unique, properties } of this.#structure.getContentTypes()) {
        for (const property of properties) {
          for (const description of [`${property.description ?? ''} `, property.description]) {
            if (this.#destroyed) {
              return;
            }

            await this.#structure.updateProperty(unique, property.unique, { description });
          }
        }
      }
    } catch (error) {
      // Umbraco refuses every change of a structure that did not load.
      console.warn('Doctype Rules: the properties of a block could not be refreshed.', error);
    } finally {
      this.#releaseLater(() => (this.#repairing = false));
    }
  }
}
