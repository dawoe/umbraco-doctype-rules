import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbBooleanState, UmbObjectState, UmbStringState } from '@umbraco-cms/backoffice/observable-api';
import { DocTypeRulesMandatoryWhenPropertyContext } from './mandatory-when-property.context.js';

const mocks = vi.hoisted(() => ({
  contexts: new Map<string, unknown>(),
  /** What a consumer is called with when its context comes or goes. */
  provide: new Map<string, (context: unknown) => void>(),
}));

vi.mock('@umbraco-cms/backoffice/class-api', () => ({
  UmbControllerBase: class {
    #consumers: Array<(context: unknown) => void> = [];
    #observers = new Map<unknown, { unsubscribe(): void }>();
    consumeContext(token: { toString(): string }, callback: (context: unknown) => void) {
      this.#consumers.push(callback);
      mocks.provide.set(String(token), callback);
      const context = mocks.contexts.get(String(token));
      if (context) {
        callback(context);
      }
    }
    observe(
      source: { subscribe(callback: (value: unknown) => void): { unsubscribe(): void } } | undefined,
      callback: (value: unknown) => void,
      alias: unknown,
    ) {
      // The order of Umbraco: the new observer runs, then the one with the same alias goes.
      const previous = this.#observers.get(alias);
      this.#observers.delete(alias);
      if (source) {
        this.#observers.set(alias, source.subscribe(callback));
      } else {
        callback(undefined);
      }
      previous?.unsubscribe();
    }
    destroy() {
      this.#consumers.forEach((callback) => callback(undefined));
      this.#observers.forEach((observer) => observer.unsubscribe());
    }
  },
}));
vi.mock('@umbraco-cms/backoffice/context-api', () => ({
  UmbContextToken: class {
    #alias: string;
    constructor(alias: string) {
      this.#alias = alias;
    }
    toString = () => this.#alias;
  },
}));
vi.mock('@umbraco-cms/backoffice/property', () => ({
  UMB_PROPERTY_CONTEXT: 'property',
  UMB_PROPERTY_DATASET_CONTEXT: 'dataset',
}));

const MANDATORY_WHEN = 'DocTypeRules.MandatoryWhenContext';

type Validation = {
  mandatory: boolean;
  mandatoryMessage: string | null;
  regEx: string | null;
  regExMessage: string | null;
};
const optional: Validation = { mandatory: false, mandatoryMessage: null, regEx: '^a', regExMessage: 'No a' };

/** Umbraco's property context, with the states it has. */
class FakeProperty {
  readonly #alias = new UmbStringState<string | undefined>('buttonText');
  readonly #variantId = new UmbObjectState<{ culture: string | null } | undefined>({ culture: null });
  readonly #validation = new UmbObjectState<Validation | undefined>(optional);
  readonly alias = this.#alias.asObservable();
  readonly variantId = this.#variantId.asObservable();
  readonly validation = this.#validation.asObservable();
  readonly setValidation = vi.fn((validation: Validation | undefined) => this.#validation.setValue(validation));
  getValidation = () => this.#validation.getValue();
  setVariantId = (variantId: { culture: string | null } | undefined) => this.#variantId.setValue(variantId);
  setAlias = (alias: string) => this.#alias.setValue(alias);
}

const setup = (validation: Validation | undefined = optional) => {
  const property = new FakeProperty();
  property.setValidation(validation);
  property.setValidation.mockClear();
  const mandatory = new UmbBooleanState(false);
  const rules = { mandatory: vi.fn(() => mandatory.asObservable()) };
  mocks.contexts.set('property', property);
  mocks.contexts.set('dataset', { getUnique: () => 'page' });
  mocks.contexts.set(MANDATORY_WHEN, rules);

  return { property, mandatory, rules, context: new DocTypeRulesMandatoryWhenPropertyContext({} as never) };
};

describe('mandatory when property context', () => {
  beforeEach(() => {
    mocks.contexts.clear();
    mocks.provide.clear();
  });

  it("switches Umbraco's mandatory on and back, and keeps the rest of the validation", () => {
    const { property, mandatory } = setup();
    expect(property.setValidation).not.toHaveBeenCalled();

    mandatory.setValue(true);
    expect(property.getValidation()).toEqual({ ...optional, mandatory: true });

    mandatory.setValue(false);
    expect(property.getValidation()).toEqual(optional);
  });

  it('asks for its own data set, alias and language', () => {
    const { property, rules } = setup();
    expect(rules.mandatory).toHaveBeenLastCalledWith('page', 'buttonText', null);

    property.setVariantId({ culture: 'da' });

    expect(rules.mandatory).toHaveBeenLastCalledWith('page', 'buttonText', 'da');
  });

  it('waits until Umbraco knows the language of the property', () => {
    const { property, rules, mandatory } = setup();
    mandatory.setValue(true);
    rules.mandatory.mockClear();

    property.setVariantId(undefined);

    expect(rules.mandatory).not.toHaveBeenCalled();
    expect(property.getValidation()?.mandatory).toBe(false);
  });

  it('leaves a property alone that is mandatory itself', () => {
    const { property, mandatory } = setup({ ...optional, mandatory: true });

    mandatory.setValue(true);
    mandatory.setValue(false);

    expect(property.setValidation).not.toHaveBeenCalled();
  });

  it('takes a new validation from Umbraco as the original, and keeps it switched on', () => {
    const { property, mandatory } = setup();
    mandatory.setValue(true);
    const changed = { ...optional, regEx: '^b' };

    property.setValidation(changed);
    expect(property.getValidation()).toEqual({ ...changed, mandatory: true });

    mandatory.setValue(false);
    expect(property.getValidation()).toEqual(changed);
  });

  it('does not switch off what became mandatory in Umbraco meanwhile', () => {
    const { property, mandatory } = setup();
    mandatory.setValue(true);
    const changed = { ...optional, mandatory: true, mandatoryMessage: 'Fill it' };

    property.setValidation(changed);
    mandatory.setValue(false);

    expect(property.getValidation()).toEqual(changed);
  });

  it('switches on as soon as Umbraco gives the validation', () => {
    const { property, mandatory } = setup();
    property.setValidation(undefined);
    mandatory.setValue(true);
    expect(property.getValidation()).toBeUndefined();

    property.setValidation(optional);

    expect(property.getValidation()?.mandatory).toBe(true);
  });

  it('switches off in destroy, and does nothing after it', () => {
    const { property, mandatory, context } = setup();
    mandatory.setValue(true);

    context.destroy();
    expect(property.getValidation()).toEqual(optional);

    mandatory.setValue(false);
    mandatory.setValue(true);
    expect(property.getValidation()).toEqual(optional);
  });

  it.each(['property', 'dataset', MANDATORY_WHEN])('switches off when the context "%s" goes, and on when it is back', (token) => {
    const { property, mandatory } = setup();
    mandatory.setValue(true);
    const context = mocks.contexts.get(token);

    mocks.provide.get(token)!(undefined);
    expect(property.getValidation()).toEqual(optional);

    mocks.provide.get(token)!(context);
    expect(property.getValidation()?.mandatory).toBe(true);
  });

  it('does nothing where no rules apply, such as the settings of a data type', () => {
    const property = new FakeProperty();
    mocks.contexts.set('property', property);
    mocks.contexts.set('dataset', { getUnique: () => 'data-type' });

    new DocTypeRulesMandatoryWhenPropertyContext({} as never);

    expect(property.setValidation).not.toHaveBeenCalled();
  });
});
