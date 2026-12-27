import type { Observable } from '@umbraco-cms/backoffice/observable-api';

/** How long the properties of a block stay away at most while its structure loads, or while the hold repairs. */
export const BLOCK_STRUCTURE_WAIT_LIMIT_MS = 10_000;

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

/** What the hold needs of the content or the settings part of a block. */
export interface BlockPartLike {
  readonly propertyViewGuard: GuardLike;
  readonly structure: StructureLike;
  readonly variantId: Observable<unknown>;
}

/**
 * Keeps Umbraco's block property list at one copy per property.
 *
 * The list (`block-workspace-view-edit-properties.element.ts`) adds a property again every time it goes over the
 * structure, and a denying rule takes away one copy. An element type with a composition makes it do so twice, and then
 * a rule no longer hides the property. While everything is denied the list adds nothing, so everything is denied until
 * the structure is complete.
 *
 * Umbraco does not tell when a composition fails to load: its `whenLoaded()` then never settles. Hence the limit, after
 * which the block shows what it has. A structure that still arrives is repaired.
 */
export class BlockPropertyListHold {
  static readonly unique = 'DocTypeRules.BlockStructure';

  #part: BlockPartLike;
  #defer: (run: () => void) => void;
  #limit: (run: () => void) => () => void;
  #cancelLimit: () => void = () => {};
  #subscriptions: Array<{ unsubscribe(): void }> = [];
  #repairing = false;
  #destroyed = false;

  /** `defer` runs something one task later; `limit` runs it after the wait limit and returns what cancels that. */
  constructor(
    part: BlockPartLike,
    defer: (run: () => void) => void = (run) => void setTimeout(run),
    limit: (run: () => void) => () => void = (run) => {
      const timer = setTimeout(run, BLOCK_STRUCTURE_WAIT_LIMIT_MS);
      return () => clearTimeout(timer);
    },
  ) {
    this.#part = part;
    this.#defer = defer;
    this.#limit = limit;
  }

  /** Call it before Umbraco's list runs for the first time, so in the callback that gives the block workspace. */
  start(): void {
    this.#holdDuring(
      () => this.#part.structure.whenLoaded(),
      () => this.#watch(),
    );
  }

  /** Call it before the guard is destroyed: Umbraco's throws when it is used after that. */
  destroy(): void {
    this.#destroyed = true;
    this.#cancelLimit();
    this.#subscriptions.forEach((subscription) => subscription.unsubscribe());
    this.#part.propertyViewGuard.removeRule(BlockPropertyListHold.unique);
  }

  /** Denies everything until the work has settled, or until the limit; from then on `isHeld` tells the work to stop. */
  #holdDuring(work: (isHeld: () => boolean) => Promise<unknown>, released: () => void): void {
    let isHeld = true;
    const release = () => {
      if (!isHeld || this.#destroyed) {
        return;
      }

      isHeld = false;
      this.#cancelLimit();
      // One task later: the list runs in the same task as a change of the structure, or in the microtasks after it.
      this.#defer(() => {
        if (!this.#destroyed) {
          this.#part.propertyViewGuard.removeRule(BlockPropertyListHold.unique);
          released();
        }
      });
    };

    this.#part.propertyViewGuard.addRule({ unique: BlockPropertyListHold.unique, permitted: false });
    this.#cancelLimit = this.#limit(release);
    work(() => isHeld && !this.#destroyed).then(release, release);
  }

  /** The list goes over the structure again when the structure or the variant changes. */
  #watch(): void {
    for (const source of [this.#part.structure.contentTypes, this.#part.variantId]) {
      let isCurrent = true;
      this.#subscriptions.push(
        source.subscribe(() => {
          // The first call is what is there already; what changes during a repair is covered by it.
          if (!isCurrent && !this.#repairing) {
            this.#repair();
          }
        }),
      );
      isCurrent = false;
    }
  }

  /**
   * The list has added copies, or is about to. Every change of the structure under a denying rule makes it take one
   * away. The changes are in the memory of this block only and are undone at once.
   */
  #repair(): void {
    this.#repairing = true;
    this.#holdDuring(
      (isHeld) => this.#touchProperties(isHeld),
      () => (this.#repairing = false),
    );
  }

  async #touchProperties(isHeld: () => boolean): Promise<void> {
    const { structure } = this.#part;

    try {
      // Umbraco makes every change wait for this. Waiting here keeps a change from coming through after the limit.
      await structure.whenLoaded();

      for (const { unique, properties } of structure.getContentTypes()) {
        for (const property of properties) {
          if (!isHeld()) {
            return;
          }

          await this.#touch(unique, property.unique);
        }
      }
    } catch (error) {
      // Umbraco refuses every change of a structure that did not load.
      if (!this.#destroyed) {
        console.warn('Doctype Rules: the properties of a block could not be refreshed.', error);
      }
    }
  }

  /** Changes the description of a property and changes it back, unless something else has changed it in between. */
  async #touch(contentType: string, unique: string): Promise<void> {
    const { structure } = this.#part;
    const find = () =>
      structure
        .getContentTypes()
        .find((candidate) => candidate.unique === contentType)
        ?.properties.find((candidate) => candidate.unique === unique);
    const property = find();

    if (!property) {
      return;
    }

    const marked = `${property.description ?? ''} `;
    await structure.updateProperty(contentType, unique, { description: marked });

    if (!this.#destroyed && find()?.description === marked) {
      await structure.updateProperty(contentType, unique, { description: property.description });
    }
  }
}
