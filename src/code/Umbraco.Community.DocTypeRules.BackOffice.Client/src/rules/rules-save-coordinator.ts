import type { RulesDraft, RulesProperty } from './rules-draft.js';
import type { LoadResult, RuleSet, SaveResult } from './types.js';

/** What the rules need to know of the saved document type. */
export interface RulesStructure {
  properties: RulesProperty[];
  containerUniques: string[];
  isElement: boolean;
  /** For messages to the editor. */
  name?: string;
  alias?: string;
}

export interface RulesSaveCoordinatorOptions {
  /** The document type whose rules are in the draft. */
  unique: string;
  draft: RulesDraft;
  save(unique: string, rules: RuleSet): Promise<SaveResult>;
  load(unique: string): Promise<LoadResult>;
  notifyFailure(message: string): void;
  /** Tells that rules were not saved, until the editor dismisses it or the returned function is called. */
  notifySaveFailure(message: string): () => void;
  notifyWarning(message: string): void;
  /** The document type as Umbraco has it after its save, `undefined` when it is not available. */
  getStructure(): RulesStructure | undefined;
  localize(key: string, ...args: string[]): string;
  /** Whether the draft is still on screen, so that saving again is possible. */
  canRetry(): boolean;
  /** Whether the workspace is in a dialog. That closes on save, so the draft goes even if it is still there now. */
  closesOnSave(): boolean;
  /** Gets only the warnings of the stored rules, without holding up the next save. */
  refreshWarnings(unique: string): void;
}

/**
 * Saves the rules after Umbraco saved the document type. Saves never overlap: a trigger during a save waits for it and
 * then sends the draft as it is at that moment. A failed save leaves the draft dirty, so the next trigger retries it.
 * A save of the same document type in another workspace only refreshes the draft; it never saves or re-keys it, because
 * this workspace's own structure may hold changes that are not saved.
 */
export class RulesSaveCoordinator {
  #options: RulesSaveCoordinatorOptions;
  #unique: string;
  #running?: Promise<void>;
  #waiting = false;
  #reloadWaiting = false;
  #sent?: RuleSet;
  /** Name or alias of the document type; kept, because a failure can come after the workspace has closed. */
  #typeName?: string;
  #dismissFailure?: () => void;

  constructor(options: RulesSaveCoordinatorOptions) {
    this.#options = options;
    this.#unique = options.unique;
  }

  /** Umbraco created the document type. */
  onCreated(unique: string): Promise<void> {
    this.#unique = unique;
    return this.#trigger();
  }

  /** Umbraco updated a document type; any other than this one is ignored. */
  async onUpdated(unique: string): Promise<void> {
    if (unique === this.#unique) {
      await this.#trigger();
    }
  }

  /**
   * Umbraco updated a document type, and it is not known whether this workspace did that. Saving could store the draft
   * for another workspace's save, so unsaved rules stay in the draft and the editor is told. Returns whether that was
   * the case.
   */
  onUnrecognisedUpdate(unique: string): boolean {
    if (unique !== this.#unique || !this.hasUnsavedChanges()) {
      return false;
    }

    this.#noteName(this.#options.getStructure());
    this.#showFailure(this.#options.localize('docTypeRules_saveNotRecognised', this.#describeType()));
    return true;
  }

  /** The document type or its rules were saved in another workspace; any other document type is ignored. */
  async onChangedElsewhere(unique: string): Promise<void> {
    if (unique === this.#unique) {
      this.#reloadWaiting = true;
      await this.#start();
    }
  }

  /** Whether leaving now would lose changes that no save is taking care of. */
  hasUnsavedChanges(): boolean {
    const { draft } = this.#options;

    if (this.#waiting) {
      return false;
    }

    // During a save the server is about to have what was sent, so that is what counts and not the rules from before it.
    return this.#sent ? !draft.equals(this.#sent) : draft.isDirty();
  }

  #trigger(): Promise<void> {
    this.#waiting = true;
    return this.#start();
  }

  #start(): Promise<void> {
    this.#running ??= this.#run();
    return this.#running;
  }

  async #run(): Promise<void> {
    while (this.#waiting || this.#reloadWaiting) {
      // Reload first, so that the editor hears about it when a waiting save replaces rules from elsewhere.
      if (this.#reloadWaiting) {
        this.#reloadWaiting = false;
        await this.#reload();
      } else {
        this.#waiting = false;
        await this.#saveOnce();
      }
    }

    this.#running = undefined;
  }

  async #reload(): Promise<void> {
    const { draft, load, localize, canRetry, notifyWarning, notifyFailure } = this.#options;
    const result = await load(this.#unique);
    const outcome = result.kind === 'loaded' ? draft.refresh(result.rules) : 'failed';

    if (!canRetry()) {
      return;
    }

    if (outcome === 'conflict') {
      notifyWarning(localize('docTypeRules_changedElsewhere'));
    } else if (outcome === 'failed') {
      notifyFailure(localize('docTypeRules_reloadFailed'));
    }
  }

  async #saveOnce(): Promise<void> {
    const { draft, getStructure, canRetry, closesOnSave, refreshWarnings } = this.#options;
    const structure = getStructure();
    this.#noteName(structure);

    if (structure) {
      draft.rekey(structure.properties, structure.containerUniques);

      // The server rejects document rules on an element type.
      if (structure.isElement) {
        draft.clearDocument();
      }
    }

    if (!draft.isDirty()) {
      this.#clearFailure();
      // The warnings depend on the document type too, for example on whether a property is mandatory.
      if (canRetry() && !closesOnSave()) {
        refreshWarnings(this.#unique);
      }
      return;
    }

    const sent = draft.get();
    this.#sent = sent;
    const result = await this.#send(sent);
    this.#sent = undefined;

    if (result.kind === 'saved') {
      draft.markSaved(result.rules, sent);
      this.#clearFailure();
    } else if (!this.#waiting) {
      this.#showFailure(this.#describe(result));
    }
  }

  async #send(rules: RuleSet): Promise<SaveResult> {
    try {
      return await this.#options.save(this.#unique, rules);
    } catch (error) {
      return { kind: 'error', message: String(error) };
    }
  }

  /** One message at a time: the newest says what matters, and none stays once the rules are saved. */
  #showFailure(message: string): void {
    this.#clearFailure();
    this.#dismissFailure = this.#options.notifySaveFailure(message);
  }

  #clearFailure(): void {
    this.#dismissFailure?.();
    this.#dismissFailure = undefined;
  }

  #noteName(structure: RulesStructure | undefined): void {
    this.#typeName = structure?.name?.trim() || structure?.alias?.trim() || this.#typeName;
  }

  #describeType(): string {
    const { localize } = this.#options;

    return this.#typeName
      ? localize('docTypeRules_namedDocumentType', this.#typeName)
      : localize('docTypeRules_unnamedDocumentType');
  }

  #describe(failure: Exclude<SaveResult, { kind: 'saved' }>): string {
    const { localize, canRetry, closesOnSave } = this.#options;
    const type = this.#describeType();

    switch (failure.kind) {
      case 'invalid':
        return localize('docTypeRules_saveInvalid', type, failure.message);
      case 'notFound':
        return localize('docTypeRules_saveNotFound', type);
      default:
        return localize(canRetry() && !closesOnSave() ? 'docTypeRules_saveFailed' : 'docTypeRules_saveFailedAfterLeaving', type);
    }
  }
}
