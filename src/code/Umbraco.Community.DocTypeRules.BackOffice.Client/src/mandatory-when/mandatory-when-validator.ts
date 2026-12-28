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
 * and are not on the screen, so that a publish stops and their tab shows it. It also speaks for a property on the screen
 * whose editor says nothing: some have no check for a missing value, or do not run it when they come. Umbraco shows a
 * message of this type on the field, as it does the server's.
 *
 * It never speaks beside another message, on the screen or not: one is enough, and an editor that comes back to two
 * would be marked by the one that goes.
 *
 * It keeps no list of its messages: they are those of its type.
 */
export class MandatoryWhenValidator extends EventTarget implements UmbValidator {
  readonly validation: MandatoryWhenValidation;
  /** Umbraco gives the focus to the first validator that is not valid, and there is nothing here to focus. */
  readonly isValid = true;

  #findMissing: () => PropertyValueRef[];
  #messages: { unsubscribe(): void };
  /** What the editors say, by path. */
  #saidByEditor = new Map<string, string>();
  /** What the editors took away since the last look, by path. */
  #takenAway = new Map<string, string>();

  /** `findMissing` gives the values that are mandatory and empty now, the same objects as long as the rules are. */
  constructor(validation: MandatoryWhenValidation, findMissing: () => PropertyValueRef[]) {
    super();
    this.validation = validation;
    this.#findMissing = findMissing;
    validation.addValidator(this);
    // Not at once: whoever listens after this would hear the list without our message before the one with it.
    this.#messages = validation.messages.messages.subscribe((messages) => {
      const saidByEditor = new Map(
        messages.filter(({ type }) => type === 'client').map(({ path, body }) => [path, body]),
      );
      this.#saidByEditor.forEach((body, path) => !saidByEditor.has(path) && this.#takenAway.set(path, body));
      this.#saidByEditor = saidByEditor;
      queueMicrotask(() => {
        this.#replaceTakenAway();
        this.removeSolved();
      });
    });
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

  /** Takes away the messages of values that are no longer missing, or that have another message. */
  removeSolved(): void {
    // Umbraco's context has no messages any more once it is destroyed.
    const messages = this.validation.messages as MandatoryWhenValidation['messages'] | undefined;
    const own = messages?.getNotFilteredMessages().filter(({ type }) => type === MANDATORY_MESSAGE_TYPE) ?? [];

    if (own.length > 0) {
      const missing = new Set(this.#findOwn().map(pathOf));
      messages?.removeMessageByKeys(own.filter(({ path }) => !missing.has(path)).map(({ key }) => key));
    }
  }

  /** Call it after the messages are gone: Umbraco can validate again when a validator goes. */
  disconnect(): void {
    this.#messages.unsubscribe();
    this.validation.removeValidator(this);
  }

  /** Umbraco clears all messages itself in a reset, just before this. None of them is to be replaced. */
  reset(): void {
    this.forgetTakenAway();
  }

  /** Call it when the messages were about another document. */
  forgetTakenAway(): void {
    this.#takenAway.clear();
  }

  focusFirstInvalidElement(): void {}

  /** Called by the validation context when it goes; the feature ends this validator with `disconnect`. */
  destroy(): void {}

  async #check(isAsked: (value: PropertyValueRef) => boolean): Promise<void> {
    const asked = this.#findMissing().filter(isAsked);

    // Umbraco calls all its validators in one go, and an editor adds its message in that call. So after this every
    // editor that has something to say has said it.
    await Promise.resolve();

    // The rules, the document or the value can be another one by now.
    const missing = this.#findOwn().filter((value) => asked.includes(value));
    missing.forEach((value) => this.#speakFor(value));

    if (missing.length > 0) {
      throw new Error('A property that is mandatory by a rule is empty.');
    }
  }

  /**
   * Repeats what an editor said about a value that is still missing, when that is taken away. Umbraco 17.9 does so with
   * the message an editor left behind when it is back on the screen and has not heard yet that it is mandatory; some
   * editors, such as tags, then say nothing until the next publish.
   */
  #replaceTakenAway(): void {
    const takenAway = this.#takenAway;

    if (takenAway.size > 0) {
      this.#takenAway = new Map();
      this.#findOwn().forEach((value) => {
        const body = takenAway.get(pathOf(value));

        if (body !== undefined) {
          this.#speakFor(value, body);
        }
      });
    }
  }

  /** Adds a message, unless there is one of ours already, whatever its text. */
  #speakFor(value: PropertyValueRef, body: string = UMB_VALIDATION_EMPTY_LOCALIZATION_KEY): void {
    const { messages } = this.validation;
    const path = pathOf(value);

    if (!messages.getNotFilteredMessages().some((message) => message.type === MANDATORY_MESSAGE_TYPE && message.path === path)) {
      messages.addMessage(MANDATORY_MESSAGE_TYPE, path, body);
    }
  }

  /** The missing values this validator speaks for: those without another message. */
  #findOwn(): PropertyValueRef[] {
    // Umbraco's context has no messages any more once it is destroyed.
    const messages = this.validation.messages as MandatoryWhenValidation['messages'] | undefined;

    if (!messages) {
      return [];
    }

    const others = new Set(
      messages
        .getNotFilteredMessages()
        .filter(({ type }) => type !== MANDATORY_MESSAGE_TYPE)
        .map(({ path }) => path),
    );
    return this.#findMissing().filter((value) => !others.has(pathOf(value)));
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
