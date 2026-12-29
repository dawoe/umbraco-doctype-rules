import type { UmbContentTypeStructureManager } from '@umbraco-cms/backoffice/content-type';
import type { UmbVariantPropertyGuardManager } from '@umbraco-cms/backoffice/property';
import type { UmbValidationContext } from '@umbraco-cms/backoffice/validation';
import { UmbVariantId } from '@umbraco-cms/backoffice/variant';
import type { EffectiveRules } from '../rules/types.js';
import { handleRemovedContainerRejections, markContainerRemoved } from './removed-container-rejections.js';

/** How long properties stay away at most while the rules load. */
export const RULES_WAIT_LIMIT_MS = 3000;

/** What a feature denies for a property: seeing it, changing it, or both. Without a culture it is for all of them. */
export type PropertyRuleDecision = { propertyKey: string; culture?: string; view?: false; write?: false };

/** What the applier needs of its target. */
export interface PropertyRuleApplierTarget {
  readonly propertyViewGuard: UmbVariantPropertyGuardManager;
  readonly propertyWriteGuard: UmbVariantPropertyGuardManager;
  readonly structure: UmbContentTypeStructureManager;
  readonly validation: UmbValidationContext | undefined;
}

/** The tabs and groups a feature wants to be gone. */
type ContainerRequest = {
  containerKeys: string[];
  /** Gone once it was called: it runs once per request. */
  onUnsupported?: () => void;
};

/** A wanted tab or group as it was when the structure last had it. */
type KnownContainer = {
  contentType: string;
  /** Its own id and those of the groups in it. */
  ids: string[];
};

const PREFIX = 'DocTypeRules.';
const LOADING = 'Loading';
const LOADING_UNIQUE = PREFIX + LOADING;

/** Whether the console was told that this Umbraco version cannot remove tabs and groups; once per page is enough. */
let isUnsupportedReported = false;

/** The start of the path of a property value, as Umbraco's `UmbDataPathPropertyValueQuery` writes it. */
const VALUE_PATH =
  /^\$\.values\[\?\(@\.alias == '([^']*)' && @\.culture == (?:null|'([^']*)')(?: && @\.segment == (?:null|'[^']*'))?\)\](?=[.[]|$)/;

/**
 * Puts the decisions of the features on Umbraco's property guards. It is the only class that touches them, and it only
 * denies: Umbraco's own permissions and the other features keep working. Removing tabs and groups from the structure
 * belongs here too.
 *
 * It keeps no list of what it added, because Umbraco clears the guards when another document loads: a feature calls
 * `set` again when it gets the rules of that document. It does remember the tabs and groups it removes, because the
 * structure no longer tells which groups were in them.
 */
export class PropertyRuleApplier {
  #target: PropertyRuleApplierTarget;
  #rules: EffectiveRules | undefined;
  #state: 'idle' | 'holding' | 'limitReached' | 'destroyed' = 'idle';
  #timer: ReturnType<typeof setTimeout> | undefined;
  #containerRequests = new Map<string, ContainerRequest>();
  #knownContainers = new Map<string, KnownContainer>();
  #pendingRemovals = new Set<string>();
  /** Whether the console was told that the structure failed to load; that does not change any more. */
  #isLoadFailureReported = false;
  #structureSubscription: { unsubscribe(): void } | undefined;

  constructor(target: PropertyRuleApplierTarget) {
    this.#target = target;
  }

  /** Replaces all decisions of the feature. A property that cannot be hidden stays visible, whatever is decided. */
  set(feature: string, decisions: PropertyRuleDecision[]): void {
    checkFeatureName(feature);

    if (this.#state === 'destroyed') {
      return;
    }

    const { propertyViewGuard, propertyWriteGuard } = this.#target;
    const hidden = decisions.filter((decision) => decision.view === false && this.#canHide(decision.propertyKey));
    const readOnly = decisions.filter((decision) => decision.write === false);

    const newlyHidden = this.#replace(propertyViewGuard, feature, hidden);
    this.#replace(propertyWriteGuard, feature, readOnly);
    this.#removeMessages(newlyHidden);
  }

  /**
   * Replaces the tabs and groups the feature removes from the editor. Their properties are hidden at once, and stay
   * hidden when the removal fails. One that holds a property that cannot be hidden stays as it is. With `[]` the
   * properties are no longer hidden; what was removed comes back when Umbraco loads the structure again.
   *
   * `onUnsupported` runs at most once per call, when this Umbraco version cannot remove a tab or group.
   */
  removeContainers(feature: string, containerKeys: string[], options: { onUnsupported?: () => void } = {}): void {
    checkFeatureName(feature);

    if (this.#state === 'destroyed') {
      return;
    }

    this.#containerRequests.set(feature, { containerKeys, onUnsupported: options.onUnsupported });
    // Compositions load later, and a structure that loads again has everything back.
    this.#structureSubscription ??= this.#target.structure.contentTypes.subscribe(() => this.#applyContainers());
    this.#applyContainers();
  }

  /**
   * The rules that say which properties cannot be hidden. For the contexts only, before the features call `set`.
   * With `undefined` nothing is checked, so a feature that gets no rules must answer with `set(feature, [])`.
   */
  useRules(rules: EffectiveRules | undefined): void {
    this.#rules = rules;
  }

  /**
   * Hides every property while the rules load, for `RULES_WAIT_LIMIT_MS` at most: a request that never answers must not
   * keep the page blank. For the contexts only. Calling it again before `release` does not start a new wait.
   */
  hold(): void {
    if (this.#state === 'idle') {
      this.#state = 'holding';
      this.#timer = setTimeout(() => {
        this.#state = 'limitReached';
        this.#removeLoadingRule();
      }, RULES_WAIT_LIMIT_MS);
    }

    if (this.#state === 'holding') {
      this.#target.propertyViewGuard.addRule({ unique: LOADING_UNIQUE, permitted: false });
    }
  }

  /** Ends the wait. For the contexts only. */
  release(): void {
    if (this.#state !== 'destroyed') {
      this.#stopWaiting('idle');
    }
  }

  /**
   * Ends the wait for good. The decisions stay: they go with the guards. For the contexts only.
   * Call it before the guards are destroyed: Umbraco's throw when they are used after that.
   */
  destroy(): void {
    this.#stopWaiting('destroyed');
    this.#structureSubscription?.unsubscribe();
    // A removal that still waits for the structure finds nothing to do.
    this.#containerRequests.clear();
  }

  #stopWaiting(state: 'idle' | 'destroyed'): void {
    clearTimeout(this.#timer);
    this.#state = state;
    this.#removeLoadingRule();
  }

  #removeLoadingRule(): void {
    this.#target.propertyViewGuard.removeRule(LOADING_UNIQUE);
  }

  #canHide(propertyKey: string): boolean {
    return this.#rules?.properties[propertyKey]?.canHide !== false;
  }

  /** Hides the properties of the wanted tabs and groups, and starts the removal of those the structure has. */
  #applyContainers(): void {
    this.#updateKnownContainers();

    for (const [feature, { containerKeys }] of this.#containerRequests) {
      const decisions = containerKeys
        .flatMap((key) => this.#findHideable(key)?.properties ?? [])
        .map(({ unique }) => ({ propertyKey: unique, view: false as const }));

      // The slash keeps these apart from the decisions of `set`.
      this.#removeMessages(this.#replace(this.#target.propertyViewGuard, `${feature}/containers`, decisions));
    }

    for (const key of this.#wantedContainers()) {
      if (this.#findHideable(key)?.isPresent) {
        void this.#removeContainer(key);
      }
    }
  }

  #wantedContainers(): Set<string> {
    return new Set([...this.#containerRequests.values()].flatMap(({ containerKeys }) => containerKeys));
  }

  #updateKnownContainers(): void {
    const contentTypes = this.#target.structure.getContentTypes();
    const wanted = this.#wantedContainers();

    for (const [key, { contentType }] of this.#knownContainers) {
      // Not when only unwanted: a feature can want it again while its type is still loaded, and the structure then no
      // longer tells which groups were in it.
      if (!wanted.has(key) && !contentTypes.some(({ unique }) => unique === contentType)) {
        this.#knownContainers.delete(key);
      }
    }

    for (const { unique, containers } of contentTypes) {
      for (const { id } of containers.filter((container) => wanted.has(container.id))) {
        const groups = containers.filter(({ parent }) => parent?.id === id);
        this.#knownContainers.set(id, { contentType: unique, ids: [id, ...groups.map((group) => group.id)] });
      }
    }
  }

  /** The tab or group with its properties; `undefined` when it is not known or holds a property that cannot be hidden. */
  #findHideable(key: string) {
    const known = this.#knownContainers.get(key);
    const contentType = this.#target.structure.getContentTypes().find(({ unique }) => unique === known?.contentType);

    if (!known || !contentType) {
      return undefined;
    }

    const properties = contentType.properties.filter(({ container }) => container && known.ids.includes(container.id));

    return properties.every(({ unique }) => this.#canHide(unique))
      ? { ...known, properties, isPresent: contentType.containers.some(({ id }) => id === key) }
      : undefined;
  }

  /** Removes the tab or group once the structure has loaded, if it is then still there and still wanted. */
  async #removeContainer(key: string): Promise<void> {
    if (this.#pendingRemovals.has(key)) {
      return;
    }

    this.#pendingRemovals.add(key);

    try {
      const { structure } = this.#target;
      // When it fails to load, Umbraco refuses every change; the properties are hidden already.
      const isLoaded = await structure.whenLoaded().then(
        () => true,
        (error) => {
          this.#reportLoadFailure(error);
          return false;
        },
      );
      const container = isLoaded && this.#wantedContainers().has(key) ? this.#findHideable(key) : undefined;

      if (!container?.isPresent) {
        return;
      }

      if (typeof structure.removeContainer !== 'function') {
        this.#reportUnsupported(key);
        return;
      }

      await structure.removeContainer(container.contentType, key, { preventRemovingProperties: true });
      handleRemovedContainerRejections();
      container.ids.forEach((id) => markContainerRemoved(id));
    } catch (error) {
      // It does not mean that this version cannot do it: Umbraco also throws while another document loads.
      console.error('Doctype Rules: a tab or group could not be removed. Its properties are hidden.', error);
    } finally {
      this.#pendingRemovals.delete(key);
    }
  }

  #reportLoadFailure(error: unknown): void {
    if (this.#state !== 'destroyed' && !this.#isLoadFailureReported) {
      this.#isLoadFailureReported = true;
      console.warn('Doctype Rules: tabs and groups are not removed, because the document type did not load. Their properties are hidden.', error);
    }
  }

  #reportUnsupported(key: string): void {
    if (!isUnsupportedReported) {
      isUnsupportedReported = true;
      console.error('Doctype Rules: this Umbraco version cannot remove tabs and groups. Their properties are hidden.');
    }

    for (const request of this.#containerRequests.values()) {
      if (request.containerKeys.includes(key)) {
        const { onUnsupported } = request;
        request.onUnsupported = undefined;
        onUnsupported?.();
      }
    }
  }

  /** Makes the feature's rules on the guard those of the decisions. Returns the decisions that were not there yet. */
  #replace(guard: UmbVariantPropertyGuardManager, feature: string, decisions: PropertyRuleDecision[]) {
    const prefix = `${PREFIX}${feature}.`;
    const present = new Set(guard.getRules().map((rule) => rule.unique));
    const wanted = new Map(
      decisions.map((decision) => {
        const culture = decision.culture === undefined ? '' : `.${decision.culture}`;
        return [`${prefix}${decision.propertyKey}${culture}`, decision];
      }),
    );
    const added = [...wanted].filter(([unique]) => !present.has(unique));
    const obsolete = [...present].filter(
      (unique) => typeof unique === 'string' && unique.startsWith(prefix) && !wanted.has(unique),
    );

    // Adding comes first, so that a property whose rule only changes its culture does not show in between.
    if (added.length > 0) {
      guard.addRules(
        added.map(([unique, { propertyKey, culture }]) => ({
          unique,
          permitted: false,
          propertyType: { unique: propertyKey },
          ...(culture === undefined ? {} : { variantId: new UmbVariantId(culture) }),
        })),
      );
    }

    if (obsolete.length > 0) {
      guard.removeRules(obsolete);
    }

    return added.map(([, decision]) => decision);
  }

  /**
   * The editor cannot solve a message of a field that is gone, whoever gave it. Umbraco submits no dialog of a block
   * with a message in it and a dialog never asks the server again, so a message of the server would keep it open. On a
   * page the server repeats its message at the next publish. Messages of other types belong to who added them.
   */
  #removeMessages(hidden: PropertyRuleDecision[]): void {
    const messages = this.#target.validation?.messages;

    if (!messages || hidden.length === 0) {
      return;
    }

    const properties = this.#target.structure.getContentTypes().flatMap((contentType) => contentType.properties);
    const hiddenValues = hidden.map(({ propertyKey, culture }) => ({
      alias: properties.find((property) => property.unique === propertyKey)?.alias,
      culture,
    }));

    const isHidden = (path: string) => {
      const match = VALUE_PATH.exec(path);
      return (
        match !== null &&
        hiddenValues.some(
          ({ alias, culture }) => alias === match[1] && (culture === undefined || culture === match[2]),
        )
      );
    };

    for (const type of ['client', 'server'] as const) {
      const paths = messages
        .getNotFilteredMessages()
        .filter((message) => message.type === type && isHidden(message.path))
        .map((message) => message.path);

      new Set(paths).forEach((path) => messages.removeMessagesByTypeAndPath(type, path));
    }
  }
}

/** Two features must not get uniques that overlap. */
function checkFeatureName(feature: string): void {
  if (!feature || feature.includes('.') || feature.includes('/') || feature === LOADING) {
    throw new Error(`Doctype Rules: "${feature}" is not a valid feature name.`);
  }
}
