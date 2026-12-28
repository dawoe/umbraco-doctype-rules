import { UMB_ACTION_EVENT_CONTEXT } from '@umbraco-cms/backoffice/action';
import { UmbContextBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import {
  UMB_DOCUMENT_TYPE_ENTITY_TYPE,
  UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT,
  UMB_EDIT_DOCUMENT_TYPE_WORKSPACE_PATH_PATTERN,
} from '@umbraco-cms/backoffice/document-type';
import { UmbEntityUpdatedEvent } from '@umbraco-cms/backoffice/entity-action';
import { UmbLocalizationController } from '@umbraco-cms/backoffice/localization-api';
import { UMB_DISCARD_CHANGES_MODAL, umbOpenModal } from '@umbraco-cms/backoffice/modal';
import { UMB_NOTIFICATION_CONTEXT } from '@umbraco-cms/backoffice/notification';
import { UmbBooleanState, UmbNumberState, UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import { OwnSaveCheck } from './own-save-check.js';
import { observeOwnerIsElement } from './owner-element-type.js';
import { RulesDraft, type RuleSection } from './rules-draft.js';
import { RulesSaveCoordinator, type RulesStructure } from './rules-save-coordinator.js';
import { RulesSavedEvent } from './rules-saved.event.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from './rules-workspace.context-token.js';
import { loadRules, saveRules } from './rules.api.js';
import { createLoadRules, createSaveRules } from './rules.requests.js';
import type { LoadResult, RuleWarning, SaveResult } from './types.js';
import { UnsavedRulesGuard } from './unsaved-rules-guard.js';

/** The rules of one opened document type. Opening another one starts a new session, so late answers cannot mix. */
interface RulesSession {
  unique: string;
  draft: RulesDraft;
  coordinator: RulesSaveCoordinator;
  /** `ready` when the draft may be edited: the rules were loaded, or the document type is new. */
  state: 'opened' | 'new' | 'loading' | 'ready' | 'failed';
  /** The first load, for what has to wait until it is done. */
  loaded?: Promise<void>;
}

/** An edit of one property's rules that is kept or discarded as a whole. */
export interface RulesPropertyHold {
  keep(): void;
  discard(): void;
}

/**
 * Holds the edited rules of the document type in the surrounding workspace and saves them after Umbraco saved the
 * document type. It only connects the draft, the save coordinator and the guard to Umbraco; the logic is in those.
 */
export class DocTypeRulesWorkspaceContext extends UmbContextBase {
  #ready = new UmbBooleanState(false);
  #loadFailed = new UmbBooleanState(false);
  #document = new UmbObjectState<RuleSection>({});
  #warnings = new UmbObjectState<RuleWarning[]>([]);
  #isElement = new UmbBooleanState(undefined);
  #changed = new UmbNumberState<number>(0);

  /** Whether the rules can be edited. False while they load and after loading failed; setters then do nothing. */
  readonly ready = this.#ready.asObservable();
  /** Whether loading the rules failed; `ready` then stays false. */
  readonly loadFailed = this.#loadFailed.asObservable();
  /** The document rules of the draft. */
  readonly document = this.#document.asObservable();
  /** What the server had to say about the stored rules. */
  readonly warnings = this.#warnings.asObservable();
  /** Whether the document type is an element type, `undefined` while it is not known. */
  readonly isElement = this.#isElement.asObservable();
  /**
   * Emits when the draft may have changed: after every edit, one that was taken back and a load. For a control that
   * depends on rules made in another one: read them again with the getters. The count itself has no meaning.
   */
  readonly changed = this.#changed.asObservable();

  #workspace?: typeof UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT.TYPE;
  #events?: typeof UMB_ACTION_EVENT_CONTEXT.TYPE;
  #notifications?: typeof UMB_NOTIFICATION_CONTEXT.TYPE;
  #session?: RulesSession;
  /** Counts what brings warnings, so that a refresh that was overtaken is not used. */
  #warningsVersion = 0;
  #ownSave = new OwnSaveCheck((message) => console.error(message));

  #localize = new UmbLocalizationController(this);
  #load = createLoadRules(this);
  #save = createSaveRules(this);

  #guard = new UnsavedRulesGuard({
    // Without a document type (it was deleted) there is nothing left to save the rules to.
    hasUnsavedRules: () => !!this.#getStructure() && !!this.#session?.coordinator.hasUnsavedChanges(),
    hasUmbracoChanges: () => !!this.#workspace?.getHasUnpersistedChanges(),
    getOwnPaths: () => this.#getOwnPaths(),
    confirmDiscard: () => umbOpenModal(this, UMB_DISCARD_CHANGES_MODAL),
    navigate: (url) => history.pushState({}, '', url),
    target: window,
  });

  constructor(host: UmbControllerHost) {
    super(host, UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT);

    this.consumeContext(UMB_NOTIFICATION_CONTEXT, (context) => {
      // Kept when the workspace closes: a save that is still running can then report its failure.
      this.#notifications = context ?? this.#notifications;
    });

    this.consumeContext(UMB_ACTION_EVENT_CONTEXT, (context) => {
      this.#events?.removeEventListener(UmbEntityUpdatedEvent.TYPE, this.#onEntityUpdated);
      this.#events?.removeEventListener(RulesSavedEvent.TYPE, this.#onRulesSaved);
      // Kept when the workspace closes, like the notifications: a save that is still running is announced through it.
      this.#events = context ?? this.#events;
      context?.addEventListener(UmbEntityUpdatedEvent.TYPE, this.#onEntityUpdated);
      context?.addEventListener(RulesSavedEvent.TYPE, this.#onRulesSaved);
    });

    this.consumeContext(UMB_DOCUMENT_TYPE_WORKSPACE_CONTEXT, (workspace) => {
      this.#workspace = workspace;

      // Umbraco sets the unique before isNew, both when it opens a document type and when it scaffolds a new one.
      this.observe(workspace?.unique, (unique) => this.#onUnique(unique), 'observeUnique');
      this.observe(workspace?.isNew, (isNew) => this.#onIsNew(isNew), 'observeIsNew');
      this.observe(
        workspace && observeOwnerIsElement(workspace),
        (isElement) => this.#isElement.setValue(isElement),
        'observeIsElement',
      );
      this.observe(
        workspace?.structure.ownerContentType,
        (contentType) => {
          // Not those of the document type that was open before: it can be a composition of this one.
          if (contentType && contentType.unique === this.#session?.unique) {
            this.#session.draft.noteAliases(contentType.properties);
          }
        },
        'observeAliases',
      );
    });
  }

  getDocument(): RuleSection {
    return this.#session?.draft.getDocument() ?? {};
  }

  setDocument(partial: RuleSection): void {
    this.#edit((draft) => draft.setDocument(partial));
  }

  getProperty(unique: string): RuleSection {
    return this.#session?.draft.getProperty(unique) ?? {};
  }

  setProperty(unique: string, alias: string, partial: RuleSection): void {
    this.#edit((draft) => draft.setProperty(unique, alias, partial));
  }

  /** Starts an edit of a property's rules; until `keep` or `discard`, its changes can be taken back. */
  holdProperty(unique: string): RulesPropertyHold {
    // The draft of now: opening another document type must not move the hold to its draft.
    const draft = this.#session?.draft;
    draft?.holdProperty(unique);

    return { keep: () => draft?.releaseProperty(unique), discard: () => draft?.restoreProperty(unique) };
  }

  getContainer(unique: string): RuleSection {
    return this.#session?.draft.getContainer(unique) ?? {};
  }

  setContainer(unique: string, partial: RuleSection): void {
    this.#edit((draft) => draft.setContainer(unique, partial));
  }

  override destroy(): void {
    this.#session = undefined;
    this.#guard.destroy();
    // Before the states: it runs the context callbacks above once more, without a context, and those set the states.
    super.destroy();
    this.#ready.destroy();
    this.#loadFailed.destroy();
    this.#document.destroy();
    this.#warnings.destroy();
    this.#isElement.destroy();
    this.#changed.destroy();
  }

  /** A change to rules that were not loaded would replace the stored ones on the next save, so it is refused. */
  #edit(change: (draft: RulesDraft) => void): void {
    if (this.#session && this.#ready.getValue()) {
      change(this.#session.draft);
    } else {
      console.warn('Doctype Rules: the rules are not loaded, so the change was ignored.');
    }
  }

  #onUnique(unique: string | null | undefined): void {
    if (!unique || unique === this.#session?.unique) {
      return;
    }

    const draft = new RulesDraft(() => this.#publish(session));
    const coordinator = new RulesSaveCoordinator({
      unique,
      draft,
      save: async (key, rules) => {
        const result = await saveRules(this.#save, key, rules);
        this.#takeWarnings(session, result);
        if (result.kind === 'saved') {
          this.#events?.dispatchEvent(new RulesSavedEvent(key, this));
        }
        return result;
      },
      load: async (key) => {
        const result = await loadRules(this.#load, key);
        this.#takeWarnings(session, result);
        return result;
      },
      notifyFailure: (message) => this.#notify('danger', message),
      notifySaveFailure: (message) => {
        const notification = this.#notifications?.stay('danger', { data: { message } });
        return () => notification?.close();
      },
      notifyWarning: (message) => this.#notify('warning', message),
      getStructure: () => (session === this.#session ? this.#getStructure() : undefined),
      localize: (key, ...args) => this.#localize.term(key, ...args),
      canRetry: () => session === this.#session,
      closesOnSave: () => !!this.#workspace?.modalContext,
      refreshWarnings: (key) => void this.#refreshWarnings(session, key),
    });
    const session: RulesSession = { unique, draft, coordinator, state: 'opened' };

    this.#session = session;
    this.#warnings.setValue([]);
    this.#publish(session);
  }

  #onIsNew(isNew: boolean | undefined): void {
    const session = this.#session;
    if (!session) {
      return;
    }

    if (isNew === true && session.state === 'opened') {
      session.state = 'new';
      this.#publish(session);
    } else if (isNew === false && session.state === 'new') {
      session.state = 'ready';
      void session.coordinator.onCreated(session.unique);
    } else if (isNew === false && session.state === 'opened') {
      session.loaded = this.#loadInto(session);
    }
  }

  async #loadInto(session: RulesSession): Promise<void> {
    session.state = 'loading';
    const result = await loadRules(this.#load, session.unique);

    if (session !== this.#session) {
      return;
    }

    if (result.kind === 'loaded') {
      session.state = 'ready';
      session.draft.load(result.rules);
      this.#takeWarnings(session, result);
    } else {
      session.state = 'failed';
      this.#publish(session);
      this.#notify('danger', this.#localize.term('docTypeRules_loadFailed'));
    }
  }

  #onEntityUpdated = (event: Event): void => {
    const updated = event as UmbEntityUpdatedEvent;
    const unique = updated.getUnique();

    if (!unique || !this.#workspace || updated.getEntityType() !== UMB_DOCUMENT_TYPE_ENTITY_TYPE) {
      return;
    }

    // All open workspaces share the event context, and the same document type can be open in two of them.
    const sender = this.#ownSave.classify(this.#workspace, updated.getEventUnique());

    if (sender === 'own') {
      void this.#session?.coordinator.onUpdated(unique);
    } else if (sender === 'foreign' || !this.#session?.coordinator.onUnrecognisedUpdate(unique)) {
      void this.#onChangedElsewhere(unique);
    }
  };

  #onRulesSaved = (event: Event): void => {
    const { unique, source } = event as RulesSavedEvent;

    if (source !== this) {
      void this.#onChangedElsewhere(unique);
    }
  };

  async #onChangedElsewhere(unique: string): Promise<void> {
    const session = this.#session;
    await session?.loaded;

    if (session?.state === 'ready' && session === this.#session) {
      await session.coordinator.onChangedElsewhere(unique);
    }
  }

  /** Gets the warnings again and leaves the draft alone. A failure is only logged: the rules themselves are fine. */
  async #refreshWarnings(session: RulesSession, unique: string): Promise<void> {
    await session.loaded;

    if (session.state !== 'ready' || session !== this.#session) {
      return;
    }

    const version = ++this.#warningsVersion;
    const result = await loadRules(this.#load, unique);

    if (session !== this.#session || version !== this.#warningsVersion) {
      return;
    }

    if (result.kind === 'loaded') {
      this.#takeWarnings(session, result);
    } else {
      console.warn('Doctype Rules: the warnings could not be refreshed, so the earlier ones stay.', result);
    }
  }

  #takeWarnings(session: RulesSession, result: LoadResult | SaveResult): void {
    if ('warnings' in result && session === this.#session) {
      this.#warningsVersion++;
      this.#warnings.setValue(result.warnings);
    }
  }

  /** Brings the observables in line with the session that is on screen. */
  #publish(session: RulesSession): void {
    if (session !== this.#session) {
      return;
    }

    this.#guard.reset();
    this.#document.setValue(session.draft.getDocument());
    this.#ready.setValue(session.state === 'new' || session.state === 'ready');
    this.#loadFailed.setValue(session.state === 'failed');
    this.#changed.setValue(this.#changed.getValue() + 1);
  }

  #getStructure(): RulesStructure | undefined {
    const contentType = this.#workspace?.structure.getOwnerContentType();

    return (
      contentType && {
        properties: contentType.properties.map(({ unique, alias }) => ({ unique, alias })),
        containerUniques: contentType.containers.map((container) => container.id),
        isElement: contentType.isElement,
        // A name can be a key of a translation, as Umbraco shows it.
        name: this.#localize.string(contentType.name),
        alias: contentType.alias,
      }
    );
  }

  /** After a create, Umbraco replaces the create URL with the edit URL: that stays in the workspace too. */
  #getOwnPaths(): string[] {
    const unique = this.#session?.unique;

    return [
      this.#workspace?.routes.getActiveLocalPath() ?? '',
      ...(unique ? [UMB_EDIT_DOCUMENT_TYPE_WORKSPACE_PATH_PATTERN.generateLocal({ unique })] : []),
    ];
  }

  #notify(color: 'danger' | 'warning', message: string): void {
    this.#notifications?.peek(color, { data: { message } });
  }
}

export { DocTypeRulesWorkspaceContext as api };
