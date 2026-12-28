import { Observable } from '@umbraco-cms/backoffice/external/rxjs';
import { UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import { isEmptyValue, isMandatory, type MandatoryRules } from '../conditions/mandatory.js';
import type { EffectiveRulesTarget, RulesTargetPart } from '../effective/effective-rules-target.js';
import type { EffectiveRules } from '../rules/types.js';
import {
  MandatoryWhenValidator,
  removeEditorMessages,
  removeServerMessages,
  type MandatoryWhenValidation,
  type PropertyValueRef,
} from './mandatory-when-validator.js';

export { MANDATORY_MESSAGE_TYPE } from './mandatory-when-validator.js';

/** What the feature needs of a target; `EffectiveRulesTarget` has it. */
export type MandatoryWhenTarget = Pick<EffectiveRulesTarget, 'part' | 'getValue' | 'observeValue'> & {
  readonly structure: Pick<EffectiveRulesTarget['structure'], 'contentTypes' | 'getContentTypes'>;
  readonly validation: MandatoryWhenValidation | undefined;
};

type Subscription = { unsubscribe(): void };
type ConditionalProperty = { propertyKey: string; rules: MandatoryRules };

/** A property that can be mandatory: on a page once per language when it varies, in a block in the block's language. */
type Candidate = PropertyValueRef & {
  rules: MandatoryRules;
  /** What the document type itself says. */
  isAlwaysMandatory: boolean;
  /** The language its conditions are judged in. */
  language: string | null;
};

/** What the feature keeps per target. */
type Followed = {
  mandatory: Candidate[];
  /** Mandatory before and not now, by key, until Umbraco's message about it is gone. */
  stopped: Map<string, Candidate>;
  validator?: MandatoryWhenValidator;
  stop(): void;
};

/**
 * Knows which properties are mandatory now by their "mandatory when" conditions. A property on the screen asks with
 * `mandatory` and switches Umbraco's own mandatory on; for the others on a page a validator adds a message.
 */
export class MandatoryWhenFeature {
  #cultures: Observable<readonly string[]>;
  #followed = new Map<MandatoryWhenTarget, Followed>();
  /** The mandatory properties of each part. */
  #mandatory = new UmbObjectState<Record<RulesTargetPart, string[]>>({ document: [], content: [], settings: [] });
  /** The properties that are on the screen, with how often. */
  #rendered = new Map<string, number>();
  #isDestroyed = false;

  /**
   * `cultures`: for a page every language it can have; for a block the one language it is on, or none when it is
   * invariant. It must emit at once.
   */
  constructor(cultures: Observable<readonly string[]>) {
    this.#cultures = cultures;
  }

  /** The `onApply` callback. The first decisions are made before it returns. */
  apply(rules: EffectiveRules | undefined, target: MandatoryWhenTarget): void {
    const followed = this.#follow(target);
    const properties = conditionalProperties(rules);

    followed.stop();
    // The messages are about the previous document, even when the rules are the same.
    followed.mandatory = [];
    followed.stopped.clear();
    followed.validator?.removeSolved();

    if (properties.length === 0) {
      followed.stop = () => {};
      this.#publish(target.part, []);
      return;
    }

    followed.stop = followValues(properties, target, this.#cultures, (candidates) =>
      this.#decide(target, followed, candidates),
    );
  }

  /**
   * Whether a property is mandatory now; emits at once and on every change. `culture` is the property's own, `null`
   * when it does not vary. A property counts as on the screen while it is subscribed to this.
   */
  mandatory(part: RulesTargetPart, alias: string, culture: string | null): Observable<boolean> {
    const key = keyIn(part, { alias, culture });
    const isMandatoryNow = this.#mandatory.asObservablePart((mandatory) => mandatory[part].includes(key));

    return new Observable<boolean>((subscriber) => {
      this.#rendered.set(key, (this.#rendered.get(key) ?? 0) + 1);
      // Before the editor hears it: Umbraco adds no message of its own next to one with the same path and text.
      this.#followed.forEach(({ validator }) => validator?.removeSolved());
      const subscription = isMandatoryNow.subscribe(subscriber);

      return () => {
        subscription.unsubscribe();
        this.#leave(key);
      };
    });
  }

  /** Takes everything back and follows nothing any more; `apply` can start again. */
  stop(): void {
    // Umbraco can destroy the context again while it is being destroyed, and on 17.9 a destroyed state cannot be set.
    if (this.#isDestroyed) {
      return;
    }

    this.#followed.forEach((followed) => {
      followed.stop();
      followed.mandatory = [];
      followed.validator?.removeSolved();
      followed.validator?.disconnect();
    });
    this.#followed.clear();
    this.#mandatory.setValue({ document: [], content: [], settings: [] });
  }

  destroy(): void {
    this.stop();
    this.#isDestroyed = true;
    this.#mandatory.destroy();
  }

  #follow(target: MandatoryWhenTarget): Followed {
    let followed = this.#followed.get(target);

    if (!followed) {
      followed = { mandatory: [], stopped: new Map(), stop: () => {} };
      this.#followed.set(target, followed);
    }

    // In a block the path of the server's message marks the field, as for Umbraco's own mandatory.
    if (target.part === 'document' && followed.validator?.validation !== target.validation) {
      const { validation } = target;
      const current = followed;
      followed.validator?.disconnect();
      followed.validator =
        validation && new MandatoryWhenValidator(validation, () => this.#findMissing(target, current.mandatory));
    }

    return followed;
  }

  #decide(target: MandatoryWhenTarget, followed: Followed, candidates: Candidate[]): void {
    const read = (alias: string, culture: string | null) => target.getValue(alias, culture);
    const previous = new Set(followed.mandatory.map((candidate) => keyIn(target.part, candidate)));
    const stoppedNow: Candidate[] = [];
    followed.mandatory = [];

    candidates.forEach((candidate) => {
      const key = keyIn(target.part, candidate);

      if (isMandatory(candidate.rules, candidate.language, read)) {
        followed.mandatory.push(candidate);
        followed.stopped.delete(key);
      } else if (previous.has(key) || followed.stopped.has(key)) {
        // Again when it is there already: the document type can have changed since.
        followed.stopped.set(key, candidate);

        if (previous.has(key) && !candidate.isAlwaysMandatory) {
          stoppedNow.push(candidate);
        }
      }
    });

    this.#removeStopped(target, followed);
    this.#publish(
      target.part,
      followed.mandatory.map((candidate) => keyIn(target.part, candidate)),
    );
    // After the editors heard that they are optional: they validate again when a message goes.
    stoppedNow.forEach((candidate) => removeServerMessages(target.validation, candidate));
    followed.validator?.removeSolved();
  }

  /**
   * Umbraco keeps the message of an editor that left the screen, also after the condition stops. An editor on the
   * screen removes it itself, and would not add it again if it were gone. It does so in a later render, so it can leave
   * before that, for example when the tab is changed at once: then it is done here when it leaves. For a property that
   * "show only when" hides, `PropertyRuleApplier` does it too.
   */
  #removeStopped(target: MandatoryWhenTarget, { stopped }: Followed): void {
    stopped.forEach((candidate, key) => {
      if (!this.#rendered.has(key)) {
        stopped.delete(key);

        if (!candidate.isAlwaysMandatory) {
          removeEditorMessages(target.validation, candidate);
        }
      }
    });
  }

  #publish(part: RulesTargetPart, mandatory: string[]): void {
    this.#mandatory.update({ [part]: mandatory });
  }

  #findMissing(target: MandatoryWhenTarget, mandatory: Candidate[]): PropertyValueRef[] {
    return mandatory.filter(
      (candidate) =>
        !this.#rendered.has(keyIn(target.part, candidate)) && isEmptyValue(target.getValue(candidate.alias, candidate.culture)),
    );
  }

  #leave(key: string): void {
    const views = (this.#rendered.get(key) ?? 0) - 1;

    if (views > 0) {
      this.#rendered.set(key, views);
    } else {
      this.#rendered.delete(key);
      this.#followed.forEach((followed, target) => this.#removeStopped(target, followed));
    }
  }
}

const keyOf = ({ alias, culture }: PropertyValueRef): string => JSON.stringify([alias, culture]);

/** A block is in one language, so there the alias is enough. */
const keyIn = (part: RulesTargetPart, { alias, culture }: PropertyValueRef): string =>
  JSON.stringify([part, alias, part === 'document' ? culture : null]);

function conditionalProperties(rules: EffectiveRules | undefined): ConditionalProperty[] {
  return Object.entries(rules?.properties ?? {}).flatMap(([propertyKey, { mandatoryWhen, showWhen }]) =>
    mandatoryWhen?.length ? [{ propertyKey, rules: { mandatoryWhen, showWhen } }] : [],
  );
}

/** Calls `decide` now and on every change of a language, the document type or a value. Returns what ends it. */
function followValues(
  properties: ConditionalProperty[],
  target: MandatoryWhenTarget,
  cultures: Observable<readonly string[]>,
  decide: (candidates: Candidate[]) => void,
): () => void {
  let currentCultures: readonly string[] = [];
  let values: Subscription[] = [];
  // Every subscription emits at once; one decision after all of them is enough.
  let subscribing = true;
  const stopValues = () => values.forEach((subscription) => subscription.unsubscribe());

  const start = () => {
    const candidates = candidatesOf(properties, target, currentCultures);

    subscribing = true;
    stopValues();
    values = valuesToFollow(candidates, target).map(({ alias, culture }) =>
      target.observeValue(alias, culture).subscribe(() => {
        if (!subscribing) {
          decide(candidates);
        }
      }),
    );
    subscribing = false;
    decide(candidates);
  };
  const startAgain = () => {
    if (!subscribing) {
      start();
    }
  };

  const sources: Subscription[] = [
    cultures.subscribe((current) => {
      currentCultures = current;
      startAgain();
    }),
    target.structure.contentTypes.subscribe(startAgain),
  ];
  start();

  return () => {
    sources.forEach((subscription) => subscription.unsubscribe());
    stopValues();
  };
}

/** The properties the document type has, with the languages they are judged in. */
function candidatesOf(
  properties: ConditionalProperty[],
  target: MandatoryWhenTarget,
  cultures: readonly string[],
): Candidate[] {
  const types = new Map(
    target.structure
      .getContentTypes()
      .flatMap((contentType) => contentType.properties)
      .map((property) => [property.unique, property]),
  );

  return properties.flatMap(({ propertyKey, rules }): Candidate[] => {
    const type = types.get(propertyKey);

    if (!type) {
      return [];
    }

    const property = {
      alias: type.alias,
      rules,
      isAlwaysMandatory: type.validation.mandatory,
    };
    const varies = conditionsOf(rules).some(({ variesByCulture }) => variesByCulture);

    if (target.part !== 'document') {
      const language = cultures[0] ?? null;
      return [{ ...property, culture: varies ? language : null, language }];
    }

    return varies
      ? cultures.map((culture) => ({ ...property, culture, language: culture }))
      : [{ ...property, culture: null, language: null }];
  });
}

/** Each once: the triggers, and on a page the property itself, whose message goes when it is filled. */
function valuesToFollow(candidates: Candidate[], target: MandatoryWhenTarget): PropertyValueRef[] {
  const values = candidates.flatMap(({ alias, culture, rules, language }) => [
    ...conditionsOf(rules).map(({ triggerAlias, triggerVariesByCulture }) => ({
      alias: triggerAlias,
      culture: triggerVariesByCulture ? language : null,
    })),
    ...(target.part === 'document' ? [{ alias, culture }] : []),
  ]);

  return [...new Map(values.map((value) => [keyOf(value), value])).values()];
}

const conditionsOf = ({ mandatoryWhen, showWhen }: MandatoryRules) => [...(mandatoryWhen ?? []), ...(showWhen ?? [])];
