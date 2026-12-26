export interface UnsavedRulesGuardOptions {
  hasUnsavedRules(): boolean;
  /** Whether Umbraco has unsaved changes itself; it then asks, and the guard must not ask a second time. */
  hasUmbracoChanges(): boolean;
  /** Parts of a URL that mean it stays inside the workspace. */
  getOwnPaths(): string[];
  /** Asks the editor. Resolves to leave and rejects to stay. */
  confirmDiscard(): Promise<unknown>;
  navigate(url: string): void;
  /** Where the router announces navigation; `window` in the backoffice. */
  target: EventTarget;
}

/**
 * Asks before the editor leaves a document type of which only the rules changed. Umbraco's own guard knows only its own
 * data and has no public way to be told about more. This one works the same way: the router's `willchangestate` event is
 * cancelled, because the answer comes later, and the navigation is repeated when the editor confirms.
 */
export class UnsavedRulesGuard {
  #options: UnsavedRulesGuardOptions;
  #asking = false;
  #allowed = false;
  #destroyed = false;

  constructor(options: UnsavedRulesGuardOptions) {
    this.#options = options;
    options.target.addEventListener('willchangestate', this.#onWillNavigate);
  }

  /** Guards again after the editor confirmed leaving; call it when there are new changes to lose. */
  reset(): void {
    this.#allowed = false;
  }

  destroy(): void {
    this.#destroyed = true;
    this.#options.target.removeEventListener('willchangestate', this.#onWillNavigate);
  }

  #onWillNavigate = (event: Event): void => {
    const destination = (event as CustomEvent<{ url?: string | URL | null }>).detail.url;

    // The router gives no URL for history.go() and history.forward(); the popstate that follows has one.
    if (!destination || this.#allowed || event.defaultPrevented) {
      return;
    }

    const url = String(destination);
    if (this.#options.getOwnPaths().some((path) => url.includes(path))) {
      return;
    }

    if (!this.#options.hasUnsavedRules() || this.#options.hasUmbracoChanges()) {
      return;
    }

    event.preventDefault();
    void this.#ask(url);
  };

  async #ask(url: string): Promise<void> {
    if (this.#asking) {
      return;
    }

    this.#asking = true;
    try {
      await this.#options.confirmDiscard();
    } catch {
      return;
    } finally {
      this.#asking = false;
    }

    if (!this.#destroyed) {
      this.#allowed = true;
      this.#options.navigate(url);
    }
  }
}
