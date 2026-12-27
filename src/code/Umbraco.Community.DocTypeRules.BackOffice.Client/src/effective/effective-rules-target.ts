import type { UmbContentTypeStructureManager } from '@umbraco-cms/backoffice/content-type';
import { createObservablePart, type Observable } from '@umbraco-cms/backoffice/observable-api';
import type { UmbVariantPropertyGuardManager } from '@umbraco-cms/backoffice/property';
import type { UmbValidationContext } from '@umbraco-cms/backoffice/validation';
import { PropertyRuleApplier } from './property-rule-applier.js';

/** A page, or the content or settings part of a block. */
export type RulesTargetPart = 'document' | 'content' | 'settings';

type RulesTargetValue = { alias: string; culture?: string | null; segment?: string | null; value?: unknown };

/** What Umbraco's document workspace context and block element manager have in common. */
export interface RulesTargetSource {
  readonly propertyViewGuard: UmbVariantPropertyGuardManager;
  readonly propertyWriteGuard: UmbVariantPropertyGuardManager;
  readonly structure: UmbContentTypeStructureManager;
  readonly values: Observable<RulesTargetValue[] | undefined>;
  getValues(): RulesTargetValue[] | undefined;
}

/** Where a feature applies its rules, the same for a page as for a part of a block. */
export class EffectiveRulesTarget {
  readonly part: RulesTargetPart;
  readonly propertyViewGuard: UmbVariantPropertyGuardManager;
  readonly propertyWriteGuard: UmbVariantPropertyGuardManager;
  readonly structure: UmbContentTypeStructureManager;
  readonly applier: PropertyRuleApplier;

  #source: RulesTargetSource;
  #getValidation: () => UmbValidationContext | undefined;

  constructor(
    part: RulesTargetPart,
    source: RulesTargetSource,
    getValidation: () => UmbValidationContext | undefined,
  ) {
    this.part = part;
    this.propertyViewGuard = source.propertyViewGuard;
    this.propertyWriteGuard = source.propertyWriteGuard;
    this.structure = source.structure;
    this.#source = source;
    this.#getValidation = getValidation;
    this.applier = new PropertyRuleApplier(this);
  }

  /** `undefined` until Umbraco provided it. */
  get validation(): UmbValidationContext | undefined {
    return this.#getValidation();
  }

  /** The value of a property now; without a culture the invariant one. Values of a segment are not looked at. */
  getValue(alias: string, culture?: string | null): unknown {
    return findValue(this.#source.getValues(), alias, culture);
  }

  /** Like `getValue`, but emits at once and then on every change of the value. */
  observeValue(alias: string, culture?: string | null): Observable<unknown> {
    return createObservablePart(this.#source.values, (values) => findValue(values, alias, culture));
  }
}

const findValue = (values: RulesTargetValue[] | undefined, alias: string, culture?: string | null): unknown =>
  values?.find((value) => value.alias === alias && (value.culture ?? null) === (culture ?? null) && !value.segment)
    ?.value;
