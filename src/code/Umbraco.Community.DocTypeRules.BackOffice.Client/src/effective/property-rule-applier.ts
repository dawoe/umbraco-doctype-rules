import type { UmbContentTypeStructureManager } from '@umbraco-cms/backoffice/content-type';
import type { UmbVariantPropertyGuardManager } from '@umbraco-cms/backoffice/property';
import type { UmbValidationContext } from '@umbraco-cms/backoffice/validation';
import { UmbVariantId } from '@umbraco-cms/backoffice/variant';
import type { EffectiveRules } from '../rules/types.js';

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

const PREFIX = 'DocTypeRules.';
const LOADING = 'Loading';
const LOADING_UNIQUE = PREFIX + LOADING;

/** The start of the path of a property value, as Umbraco's `UmbDataPathPropertyValueQuery` writes it. */
const VALUE_PATH =
  /^\$\.values\[\?\(@\.alias == '([^']*)' && @\.culture == (?:null|'([^']*)')(?: && @\.segment == (?:null|'[^']*'))?\)\](?=[.[]|$)/;

/**
 * Puts the decisions of the features on Umbraco's property guards. It is the only class that touches them, and it only
 * denies: Umbraco's own permissions and the other features keep working. Removing tabs and groups from the structure
 * belongs here too.
 *
 * It keeps no list of what it added, because Umbraco clears the guards when another document loads: a feature calls
 * `set` again when it gets the rules of that document.
 */
export class PropertyRuleApplier {
  #target: PropertyRuleApplierTarget;
  #rules: EffectiveRules | undefined;
  #state: 'idle' | 'holding' | 'limitReached' | 'destroyed' = 'idle';
  #timer: ReturnType<typeof setTimeout> | undefined;

  constructor(target: PropertyRuleApplierTarget) {
    this.#target = target;
  }

  /** Replaces all decisions of the feature. A property that cannot be hidden stays visible, whatever is decided. */
  set(feature: string, decisions: PropertyRuleDecision[]): void {
    if (!feature || feature.includes('.') || feature === LOADING) {
      throw new Error(`Doctype Rules: "${feature}" is not a valid feature name.`);
    }

    if (this.#state === 'destroyed') {
      return;
    }

    const { propertyViewGuard, propertyWriteGuard } = this.#target;
    const hidden = decisions.filter((decision) => decision.view === false && this.#canHide(decision.propertyKey));
    const readOnly = decisions.filter((decision) => decision.write === false);

    const newlyHidden = this.#replace(propertyViewGuard, feature, hidden);
    this.#replace(propertyWriteGuard, feature, readOnly);
    this.#removeClientMessages(newlyHidden);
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

  /** The editor cannot solve a message of a field that is gone. What the server said stays. */
  #removeClientMessages(hidden: PropertyRuleDecision[]): void {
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

    const paths = messages
      .getNotFilteredMessages()
      .filter((message) => message.type === 'client' && isHidden(message.path))
      .map((message) => message.path);

    new Set(paths).forEach((path) => messages.removeMessagesByTypeAndPath('client', path));
  }
}
