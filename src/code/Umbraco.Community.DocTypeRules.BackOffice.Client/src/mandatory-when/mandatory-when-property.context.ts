import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { mergeObservables } from '@umbraco-cms/backoffice/observable-api';
import { UMB_PROPERTY_CONTEXT, UMB_PROPERTY_DATASET_CONTEXT } from '@umbraco-cms/backoffice/property';
import { UMB_DOCTYPE_MANDATORY_WHEN_CONTEXT } from './mandatory-when.context-token.js';

type PropertyContext = typeof UMB_PROPERTY_CONTEXT.TYPE;

/**
 * Lives with a property on the screen and switches Umbraco's own mandatory on while a "mandatory when" condition
 * holds: the marker, the message and what the editor calls empty are then Umbraco's. The document type itself is
 * never changed.
 */
export class DocTypeRulesMandatoryWhenPropertyContext extends UmbControllerBase {
  #property: PropertyContext | undefined;
  #dataset: typeof UMB_PROPERTY_DATASET_CONTEXT.TYPE | undefined;
  #rules: typeof UMB_DOCTYPE_MANDATORY_WHEN_CONTEXT.TYPE | undefined;

  #isMandatory = false;
  /** Whether the property's mandatory is on because of this class, and not because of the document type. */
  #isSwitchedOn = false;
  /** True while this class sets the validation, whose observable emits before that call returns. */
  #isSwitching = false;

  constructor(host: UmbControllerHost) {
    super(host);

    this.consumeContext(UMB_PROPERTY_CONTEXT, (property) => {
      // While the old one is still known. Umbraco also calls this, without a context, when the property goes.
      this.#setMandatory(false);
      this.#property = property;
      this.#observeValidation();
      this.#observeMandatory();
    });
    this.consumeContext(UMB_PROPERTY_DATASET_CONTEXT, (dataset) => {
      this.#dataset = dataset;
      this.#observeMandatory();
    });
    // The nearest one: that of the block for a property in a block, otherwise that of the page.
    this.consumeContext(UMB_DOCTYPE_MANDATORY_WHEN_CONTEXT, (rules) => {
      this.#rules = rules;
      this.#observeMandatory();
    });
  }

  #observeValidation(): void {
    this.observe(
      this.#property?.validation,
      (validation) => {
        if (!this.#isSwitching) {
          // Umbraco set another one, so what was switched on is gone.
          this.#isSwitchedOn = false;
          if (validation) {
            this.#apply();
          }
        }
      },
      'observeValidation',
    );
  }

  #observeMandatory(): void {
    const property = this.#property;
    const dataset = this.#dataset;
    const rules = this.#rules;

    if (!property || !dataset || !rules) {
      this.observe(undefined, () => {}, 'observeProperty');
      this.observe(undefined, () => this.#setMandatory(false), 'observeMandatory');
      return;
    }

    this.observe(
      mergeObservables([property.alias, property.variantId], ([alias, variantId]) =>
        // Umbraco knows the language of the property only after it read its type.
        alias && variantId ? { alias, culture: variantId.culture } : undefined,
      ),
      (value) =>
        this.observe(
          value && rules.mandatory(dataset.getUnique(), value.alias, value.culture),
          (isMandatory) => this.#setMandatory(isMandatory ?? false),
          'observeMandatory',
        ),
      'observeProperty',
    );
  }

  #setMandatory(isMandatory: boolean): void {
    this.#isMandatory = isMandatory;
    this.#apply();
  }

  #apply(): void {
    const validation = this.#property?.getValidation();

    if (!validation) {
      return;
    }

    if (this.#isMandatory && !validation.mandatory) {
      this.#isSwitchedOn = true;
      this.#switch({ ...validation, mandatory: true });
    } else if (!this.#isMandatory && this.#isSwitchedOn) {
      this.#isSwitchedOn = false;
      this.#switch({ ...validation, mandatory: false });
    }
  }

  #switch(validation: NonNullable<ReturnType<PropertyContext['getValidation']>>): void {
    this.#isSwitching = true;
    this.#property?.setValidation(validation);
    this.#isSwitching = false;
  }
}
