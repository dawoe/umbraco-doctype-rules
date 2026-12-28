import {
  UMB_VALIDATION_EMPTY_LOCALIZATION_KEY,
  UmbDataPathPropertyValueQuery,
  type UmbValidationContext,
  type UmbValidator,
} from '@umbraco-cms/backoffice/validation';
import type { UmbVariantId } from '@umbraco-cms/backoffice/variant';

export const MANDATORY_MESSAGE_TYPE = 'DocTypeRules.MandatoryWhen';

/** What the validator needs of Umbraco's validation context. */
export type MandatoryWhenValidation = Pick<UmbValidationContext, 'messages' | 'addValidator' | 'removeValidator'>;

/** The value of a property; without a language the invariant one. */
export type PropertyValueRef = { alias: string; culture: string | null };

/**
 * Umbraco validates the editors on the screen. This validator speaks for the properties that are mandatory by a rule
 * and are not on the screen, so that a publish stops and their tab shows it.
 *
 * It keeps no list of its messages: they are those of its type.
 */
export class MandatoryWhenValidator extends EventTarget implements UmbValidator {
  readonly validation: MandatoryWhenValidation;
  /** Umbraco gives the focus to the first validator that is not valid, and there is nothing here to focus. */
  readonly isValid = true;

  #findMissing: () => PropertyValueRef[];

  /** `findMissing` gives the values that are mandatory, empty and not on the screen now. */
  constructor(validation: MandatoryWhenValidation, findMissing: () => PropertyValueRef[]) {
    super();
    this.validation = validation;
    this.#findMissing = findMissing;
    validation.addValidator(this);
  }

  /**
   * Umbraco 17.0 validates without saying which languages are published, and later versions do so too when an editor
   * comes or goes. A property that varies is then left to the server, which was asked about the right languages:
   * a message for another language would stop the publish.
   */
  validate(): Promise<void> {
    return this.#check(({ culture }) => culture === null);
  }

  /** Umbraco 17.4 calls this instead of `validate` when languages are saved or published. */
  validateByVariantIds(variantIds: UmbVariantId[]): Promise<void> {
    return this.#check(({ culture }) =>
      variantIds.some((variantId) => !variantId.segment && (culture === null || culture === variantId.culture)),
    );
  }

  /** Takes away the messages of values that are no longer missing. */
  removeSolved(): void {
    // Umbraco's context has no messages any more once it is destroyed.
    const messages = this.validation.messages as MandatoryWhenValidation['messages'] | undefined;
    const own = messages?.getNotFilteredMessages().filter(({ type }) => type === MANDATORY_MESSAGE_TYPE) ?? [];

    if (own.length > 0) {
      const missing = new Set(this.#findMissing().map(pathOf));
      messages?.removeMessageByKeys(own.filter(({ path }) => !missing.has(path)).map(({ key }) => key));
    }
  }

  /** Call it after the messages are gone: Umbraco can validate again when a validator goes. */
  disconnect(): void {
    this.validation.removeValidator(this);
  }

  /** Umbraco clears all messages itself in a reset. */
  reset(): void {}

  focusFirstInvalidElement(): void {}

  /** Called by the validation context when it goes; the feature ends this validator with `disconnect`. */
  destroy(): void {}

  #check(isAsked: (value: PropertyValueRef) => boolean): Promise<void> {
    const missing = this.#findMissing().filter(isAsked);

    // Umbraco adds no second message of the same type, path and body.
    missing.forEach((value) =>
      this.validation.messages.addMessage(MANDATORY_MESSAGE_TYPE, pathOf(value), UMB_VALIDATION_EMPTY_LOCALIZATION_KEY),
    );

    return missing.length > 0 ? Promise.reject() : Promise.resolve();
  }
}

/**
 * Takes away what Umbraco's editor said about a value before it left the screen. Umbraco keeps that message until the
 * editor is back, and then only some versions remove it. A block that reports to the page takes the page's copy away
 * too.
 *
 * Whatever the message says: every editor has its own text for a missing value and its own idea of missing. A message
 * that stays makes the page unpublishable; when one too many goes, the server still refuses a wrong length or number
 * of items and marks the field.
 */
export function removeEditorMessages(validation: MandatoryWhenValidation | undefined, value: PropertyValueRef): void {
  // Umbraco's context has no messages any more once it is destroyed.
  const messages = validation?.messages as MandatoryWhenValidation['messages'] | undefined;
  messages?.removeMessagesByTypeAndPath('client', pathOf(value));
}

/**
 * Takes away what the server said about a value. Umbraco does so only when the value changes or the page is published
 * again; a block in a dialog does neither, and cannot be submitted while the message is there. A message about
 * something else is back at the next publish.
 */
export function removeServerMessages(validation: MandatoryWhenValidation | undefined, value: PropertyValueRef): void {
  // As above.
  const messages = validation?.messages as MandatoryWhenValidation['messages'] | undefined;
  messages?.removeMessagesByTypeAndPath('server', pathOf(value));
}

/** The path Umbraco gives the editor of the value. */
const pathOf = ({ alias, culture }: PropertyValueRef): string =>
  `$.values[${UmbDataPathPropertyValueQuery({ alias, culture, segment: null })}].value`;
