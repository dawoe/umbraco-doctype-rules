import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createObservablePart, UmbArrayState } from '@umbraco-cms/backoffice/observable-api';
import type { UmbVariantId } from '@umbraco-cms/backoffice/variant';
// Umbraco's own class: the messages must work with it. The module that exports it does not load here.
import { UmbValidationController } from '../../node_modules/@umbraco-cms/backoffice/dist-cms/packages/core/validation/controllers/validation.controller.js';
import type { EffectiveConditionModel } from '../api/index.js';
import type { EffectiveRules } from '../rules/types.js';
import { MANDATORY_MESSAGE_TYPE, MandatoryWhenFeature, type MandatoryWhenTarget } from './mandatory-when-feature.js';

vi.mock('@umbraco-cms/backoffice/validation', async () => ({
  ...(await import('../../node_modules/@umbraco-cms/backoffice/dist-cms/packages/core/validation/const.js')),
  ...(await import(
    '../../node_modules/@umbraco-cms/backoffice/dist-cms/packages/core/validation/utils/data-path-property-value-query.function.js'
  )),
}));

type Value = { alias: string; culture: string | null; value: unknown };
type FakeValidation = { mandatory: boolean };
type FakeType = { unique: string; properties: Array<{ unique: string; alias: string; validation: FakeValidation }> };

const host = {
  addUmbController() {},
  removeUmbController() {},
  hasUmbController: () => false,
  getHostElement: () => undefined,
} as never;

/** A page or a part of a block: its values, its document type and Umbraco's own validation. */
class FakeTarget {
  #values = new UmbArrayState<Value>([], (value) => `${value.alias}|${value.culture}`);
  readonly types = new UmbArrayState<FakeType>([], (type) => type.unique);
  readonly structure = {
    contentTypes: this.types.asObservable(),
    getContentTypes: () => this.types.getValue(),
  } as unknown as MandatoryWhenTarget['structure'];
  readonly part: MandatoryWhenTarget['part'];
  validation: UmbValidationController | undefined = new UmbValidationController(host);

  constructor(part: MandatoryWhenTarget['part'] = 'document', aliases = ['buttonText', 'summary']) {
    this.part = part;
    this.types.setValue([typeWith(aliases)]);
  }

  change(alias: string, value: unknown, culture: string | null = null) {
    this.#values.appendOne({ alias, culture, value });
  }
  getValue(alias: string, culture?: string | null) {
    return this.#find(this.#values.getValue(), alias, culture);
  }
  observeValue(alias: string, culture?: string | null) {
    return createObservablePart(this.#values.asObservable(), (values) => this.#find(values, alias, culture));
  }
  get messages() {
    return this.validation!.messages.getNotFilteredMessages();
  }

  #find(values: Value[], alias: string, culture: string | null = null) {
    return values.find((value) => value.alias === alias && value.culture === culture)?.value;
  }
}

// The key of a property is its alias with "Key" behind it.
const typeWith = (aliases: string[], validation: FakeValidation = { mandatory: false }): FakeType => ({
  unique: 'type',
  properties: aliases.map((alias) => ({ unique: `${alias}Key`, alias, validation })),
});

const isOn = (triggerAlias: string, more: Partial<EffectiveConditionModel> = {}): EffectiveConditionModel => ({
  triggerAlias,
  kind: 'boolean',
  comparison: 'equals',
  value: 'true',
  ...more,
});

const rulesWith = (properties: EffectiveRules['properties']): EffectiveRules => ({
  documentTypeKey: 'type',
  document: {},
  properties,
  containers: {},
});

const buttonText = rulesWith({ buttonTextKey: { mandatoryWhen: [isOn('toggle')] } });
const varying = { variesByCulture: true, triggerVariesByCulture: true };
const varyingButtonText = rulesWith({ buttonTextKey: { mandatoryWhen: [isOn('toggle', varying)] } });

const pathOf = (alias: string, culture: string | null = null) =>
  `$.values[?(@.alias == '${alias}' && @.culture == ${culture ? `'${culture}'` : 'null'} && @.segment == null)].value`;
const variant = (culture: string | null, segment: string | null = null) => ({ culture, segment }) as UmbVariantId;

const setup = (cultures: string[] = []) => {
  const languages = new UmbArrayState<string>(cultures, (culture) => culture);

  return { languages, feature: new MandatoryWhenFeature(languages.asObservable()) };
};

/** What a property on the screen hears; `leave` is its tab going away. */
const show = (
  feature: MandatoryWhenFeature,
  alias = 'buttonText',
  culture: string | null = null,
  part: MandatoryWhenTarget['part'] = 'document',
) => {
  const heard: boolean[] = [];
  const subscription = feature.mandatory(part, alias, culture).subscribe((mandatory) => heard.push(mandatory));

  return { heard, leave: () => subscription.unsubscribe() };
};

const apply = (feature: MandatoryWhenFeature, rules: EffectiveRules | undefined, target: FakeTarget) =>
  feature.apply(rules, target);

const isValid = (target: FakeTarget) =>
  target.validation!.validate().then(
    () => true,
    () => false,
  );

/** What Umbraco 17.4 calls on its validators when languages are published; 17.0.2 does not know it. */
const isValidIn = async (target: FakeTarget, variantIds: UmbVariantId[]) => {
  const add = vi.mocked(target.validation!.addValidator);
  const validator = add.mock.lastCall![0] as unknown as { validateByVariantIds(ids: UmbVariantId[]): Promise<void> };

  return validator.validateByVariantIds(variantIds).then(
    () => true,
    () => false,
  );
};

describe('mandatory when feature', () => {
  beforeEach(() => {
    // Umbraco lists the messages in the console when a validation fails.
    vi.spyOn(console, 'warn').mockImplementation(() => {});
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  describe('mandatory', () => {
    it('follows the trigger, and says nothing when the answer stays the same', () => {
      const { feature } = setup();
      const target = new FakeTarget();
      const { heard } = show(feature);

      apply(feature, buttonText, target);
      target.change('toggle', false);
      expect(heard).toEqual([false]);

      target.change('toggle', true);
      target.change('toggle', '1');
      target.change('other', 'x');
      expect(heard).toEqual([false, true]);

      target.change('toggle', false);
      expect(heard).toEqual([false, true, false]);
    });

    it('is answered before apply returns, also for a subscriber that comes later', () => {
      const { feature } = setup();
      const target = new FakeTarget();
      target.change('toggle', true);
      const early = show(feature);

      apply(feature, buttonText, target);

      expect(early.heard).toEqual([false, true]);
      expect(show(feature).heard).toEqual([true]);
      expect(show(feature, 'summary').heard).toEqual([false]);
    });

    it('needs the property to be shown, and follows what shows it', () => {
      const { feature } = setup();
      const target = new FakeTarget();
      const rules = rulesWith({ buttonTextKey: { mandatoryWhen: [isOn('toggle')], showWhen: [isOn('visible')] } });
      target.change('toggle', true);

      apply(feature, rules, target);
      const { heard } = show(feature);
      expect(heard).toEqual([false]);

      target.change('visible', true);
      target.change('visible', false);
      expect(heard).toEqual([false, true, false]);
    });

    it('is decided per language, also for a language that is added later', () => {
      const { feature, languages } = setup(['en-US', 'da']);
      const target = new FakeTarget();
      target.change('toggle', true, 'da');
      apply(feature, varyingButtonText, target);
      const english = show(feature, 'buttonText', 'en-US');
      const danish = show(feature, 'buttonText', 'da');
      const dutch = show(feature, 'buttonText', 'nl');

      expect([english.heard, danish.heard]).toEqual([[false], [true]]);

      languages.appendOne('nl');
      target.change('toggle', true, 'nl');
      expect(dutch.heard).toEqual([false, true]);
      expect(english.heard).toEqual([false]);
    });

    it('waits for a property that the document type does not have yet', () => {
      const { feature } = setup();
      const target = new FakeTarget('document', []);
      target.change('toggle', true);
      apply(feature, buttonText, target);
      const { heard } = show(feature);
      expect(heard).toEqual([false]);

      target.types.setValue([typeWith(['buttonText'])]);

      expect(heard).toEqual([false, true]);
    });

    it('keeps the parts of a block apart, reads the language of the block and adds no validator', () => {
      const { feature } = setup(['da']);
      const content = new FakeTarget('content');
      const settings = new FakeTarget('settings');
      const addValidator = vi.spyOn(content.validation!, 'addValidator');
      const inContent = show(feature, 'buttonText', null, 'content');
      const inSettings = show(feature, 'buttonText', 'da', 'settings');

      apply(feature, varyingButtonText, content);
      apply(feature, varyingButtonText, settings);
      content.change('toggle', true, 'da');

      expect(inContent.heard).toEqual([false, true]);
      expect(inSettings.heard).toEqual([false]);
      expect(addValidator).not.toHaveBeenCalled();
    });
  });

  describe('a property that is not on the screen', () => {
    const missing = () => {
      const { feature, languages } = setup(['en-US', 'da']);
      const target = new FakeTarget();
      vi.spyOn(target.validation!, 'addValidator');
      target.change('toggle', true);
      apply(feature, buttonText, target);

      return { feature, languages, target };
    };

    it('gets one message when Umbraco validates, not earlier', async () => {
      const { target } = missing();
      expect(target.messages).toEqual([]);

      expect(await isValid(target)).toBe(false);
      expect(await isValid(target)).toBe(false);

      expect(target.messages).toEqual([
        {
          type: MANDATORY_MESSAGE_TYPE,
          key: expect.any(String),
          path: pathOf('buttonText'),
          body: '#validation_invalidEmpty',
        },
      ]);
    });

    it.each([
      ['the property is filled', (target: FakeTarget) => target.change('buttonText', 'Read more')],
      ['the condition stops holding', (target: FakeTarget) => target.change('toggle', false)],
      ['the property leaves the document type', (target: FakeTarget) => target.types.setValue([typeWith([])])],
    ])('loses the message when %s', async (_, change) => {
      const { target } = missing();
      await isValid(target);

      change(target);

      expect(target.messages).toEqual([]);
      expect(await isValid(target)).toBe(true);
    });

    it('loses the message when it is hidden by its own condition', async () => {
      const { feature, target } = missing();
      const rules = rulesWith({ buttonTextKey: { mandatoryWhen: [isOn('toggle')], showWhen: [isOn('visible')] } });
      target.change('visible', true);
      apply(feature, rules, target);
      await isValid(target);
      expect(target.messages).toHaveLength(1);

      target.change('visible', false);

      expect(target.messages).toEqual([]);
    });

    it('loses the message Umbraco left there when the condition stops holding', () => {
      const { feature, target } = missing();
      const { leave } = show(feature);
      // Umbraco keeps the messages of an editor that leaves the screen, and only that editor would remove them.
      target.validation!.messages.addMessage('client', pathOf('buttonText'), 'Empty');
      target.validation!.messages.addMessage('client', pathOf('summary'), 'Too long');
      leave();

      target.change('toggle', false);

      expect(target.messages.map(({ path }) => path)).toEqual([pathOf('summary')]);
    });

    it('leaves the message of an editor on the screen to that editor', () => {
      const { feature, target } = missing();
      show(feature);
      target.validation!.messages.addMessage('client', pathOf('buttonText'), 'Empty');

      target.change('toggle', false);

      expect(target.messages).toHaveLength(1);
    });

    // The page is refused by that message, and one is enough.
    it.each(['client', 'server'] as const)('gets no message beside a %s message, which it does not count as its own', async (type) => {
      const { target } = missing();
      target.validation!.messages.addMessage(type, pathOf('buttonText'), 'Pick one');
      const types: string[] = [];
      target.validation!.messages.messages.subscribe((messages) => types.push(...messages.map((message) => message.type)));

      expect(await isValid(target)).toBe(false);
      expect(await isValid(target)).toBe(false);

      // Not for a moment either.
      expect(new Set(types)).toEqual(new Set([type]));

      target.change('buttonText', 'Read more');
      expect(target.messages.map((message) => message.type)).toEqual([type]);
    });

    it('loses ours when a message of another comes later', async () => {
      const { target } = missing();
      await isValid(target);

      target.validation!.messages.addMessage('server', pathOf('buttonText'), 'Refused');
      await new Promise<void>((resolve) => queueMicrotask(resolve));

      expect(target.messages.map(({ type }) => type)).toEqual(['server']);
    });

    describe('that varies by language', () => {
      const missingInAll = () => {
        const { feature, target } = missing();
        target.change('toggle', true, 'en-US');
        target.change('toggle', true, 'da');
        apply(feature, varyingButtonText, target);

        return target;
      };

      it('is judged in the languages that are validated', async () => {
        const target = missingInAll();

        expect(await isValidIn(target, [variant('da')])).toBe(false);
        expect(target.messages.map(({ path }) => path)).toEqual([pathOf('buttonText', 'da')]);

        expect(await isValidIn(target, [variant('nl')])).toBe(true);
        expect(await isValidIn(target, [variant('en-US'), variant('da')])).toBe(false);
        expect(target.messages).toHaveLength(2);
      });

      it('is left to the server when Umbraco does not say which languages it validates', async () => {
        const target = missingInAll();

        expect(await isValid(target)).toBe(true);
        expect(target.messages).toEqual([]);
      });
    });

    it('that does not vary is judged in every language', async () => {
      const { target } = missing();

      expect(await isValidIn(target, [variant('da')])).toBe(false);
      expect(target.messages.map(({ path }) => path)).toEqual([pathOf('buttonText')]);
    });

    it('leaves the focus to a field that is on the screen', async () => {
      const { target } = missing();
      const field = {
        isValid: false,
        validate: () => Promise.reject(),
        focusFirstInvalidElement: vi.fn(),
        reset() {},
        destroy() {},
      };
      target.validation!.addValidator(field as never);

      await isValid(target);

      expect(field.focusFirstInvalidElement).toHaveBeenCalled();
    });
  });

  // Umbraco's tags editor says nothing until the next publish when its tab is opened, and its upload editor never does.
  describe('a property on the screen', () => {
    /** What Umbraco's validator of an editor does: its message is there before `validate` returns. */
    const addEditor = (target: FakeTarget, body = 'Pick one', culture: string | null = null) => {
      const path = pathOf('buttonText', culture);
      const editor = {
        isValid: false,
        validate: () => {
          target.validation!.messages.addMessage('client', path, body);
          return Promise.reject();
        },
        focusFirstInvalidElement() {},
        reset() {},
        destroy() {},
      };
      target.validation!.addValidator(editor as never);

      return editor;
    };
    const shown = (rules = buttonText, culture: string | null = null) => {
      const { feature } = setup(['en-US', 'da']);
      const target = new FakeTarget();
      vi.spyOn(target.validation!, 'addValidator');
      target.change('toggle', true, culture);
      apply(feature, rules, target);

      return { feature, target, field: show(feature, 'buttonText', culture) };
    };
    const own = { type: MANDATORY_MESSAGE_TYPE, path: pathOf('buttonText'), body: '#validation_invalidEmpty' };
    const settled = () => new Promise<void>((resolve) => queueMicrotask(resolve));

    it('gets one message when its editor says nothing', async () => {
      const { target } = shown();

      expect(await isValid(target)).toBe(false);
      expect(await isValid(target)).toBe(false);

      expect(target.messages).toEqual([expect.objectContaining(own)]);
    });

    it.each(['before', 'after'])('keeps only the message of an editor that was added %s ours', async (order) => {
      const { feature } = setup();
      const target = new FakeTarget();
      target.change('toggle', true);
      if (order === 'before') {
        addEditor(target);
      }
      apply(feature, buttonText, target);
      show(feature);
      if (order === 'after') {
        addEditor(target);
      }
      const types: string[] = [];
      target.validation!.messages.messages.subscribe((messages) => types.push(...messages.map(({ type }) => type)));

      expect(await isValid(target)).toBe(false);
      await settled();

      // Not for a moment either.
      expect(new Set(types)).toEqual(new Set(['client']));
      expect(target.messages).toHaveLength(1);
    });

    it.each(['client', 'server'] as const)('loses ours when a %s message comes later', async (type) => {
      const { target } = shown();
      await isValid(target);

      target.validation!.messages.addMessage(type, pathOf('buttonText'), 'Later');
      await settled();

      expect(target.messages.map(({ body }) => body)).toEqual(['Later']);
    });

    it('keeps ours when a message about something else comes', async () => {
      const { target } = shown();
      await isValid(target);

      target.validation!.messages.addMessage('client', pathOf('summary'), 'Too long');
      await settled();

      expect(target.messages).toHaveLength(2);
    });

    it('keeps the message it got before its tab was opened', async () => {
      const { feature, target, field } = shown();
      field.leave();
      await isValid(target);

      show(feature);
      await settled();

      expect(target.messages).toEqual([expect.objectContaining(own)]);
    });

    // Umbraco 17.9 does that when the editor is back on the screen, before the editor hears that it is mandatory.
    describe('whose editor takes its message away', () => {
      const withEditorMessage = () => {
        const { feature, target, field } = shown();
        target.validation!.messages.addMessage('client', pathOf('buttonText'), 'Pick one');

        return { feature, target, field };
      };
      const takeAway = (target: FakeTarget) =>
        target.validation!.messages.removeMessagesByTypeAndPath('client', pathOf('buttonText'));

      it.each([false, true])('gets its text back while it is still empty, also before it is back (%s)', async (isBack) => {
        const { feature, target, field } = withEditorMessage();
        field.leave();
        if (isBack) {
          show(feature);
        }

        takeAway(target);
        await settled();

        const inItsPlace = [expect.objectContaining({ ...own, body: 'Pick one' })];
        expect(target.messages).toEqual(inItsPlace);
        expect(await isValid(target)).toBe(false);
        expect(target.messages).toEqual(inItsPlace);

        target.change('buttonText', 'Read more');
        expect(target.messages).toEqual([]);
      });

      it.each([
        ['is filled', (target: FakeTarget) => target.change('buttonText', 'Read more')],
        ['is no longer mandatory', (target: FakeTarget) => target.change('toggle', false)],
        ['has a message of the server', (target: FakeTarget) => target.validation!.messages.addMessage('server', pathOf('buttonText'), 'Refused')],
      ])('gets nothing when it %s', async (_, change) => {
        const { target } = withEditorMessage();

        takeAway(target);
        change(target);
        await settled();

        expect(target.messages.map(({ type }) => type)).not.toContain(MANDATORY_MESSAGE_TYPE);
      });

      it('gets nothing when Umbraco resets the validation, or another document comes', async () => {
        const { target } = withEditorMessage();
        target.validation!.reset();
        await settled();
        expect(target.messages).toEqual([]);

        const next = withEditorMessage();
        takeAway(next.target);
        apply(next.feature, buttonText, next.target);
        await settled();
        expect(next.target.messages).toEqual([]);
      });

      it('gets nothing for the message of another property', async () => {
        const { target } = withEditorMessage();
        target.validation!.messages.addMessage('client', pathOf('summary'), 'Too long');

        target.validation!.messages.removeMessagesByTypeAndPath('client', pathOf('summary'));
        await settled();

        expect(target.messages.map(({ type }) => type)).toEqual(['client']);
      });

      it('does not go back and forth with an editor that has a text of its own', async () => {
        const { target } = withEditorMessage();
        let changes = 0;
        takeAway(target);
        await settled();
        target.validation!.messages.messages.subscribe(() => changes++);

        target.validation!.messages.addMessage('client', pathOf('buttonText'), 'Pick one');
        await new Promise((resolve) => setTimeout(resolve));

        expect(target.messages.map(({ type }) => type)).toEqual(['client']);
        // What is there, the editor's message, and ours that goes.
        expect(changes).toBe(3);
      });
    });

    it.each([
      ['it is filled', (target: FakeTarget) => target.change('buttonText', 'Read more')],
      ['the condition stops holding', (target: FakeTarget) => target.change('toggle', false)],
      ['it leaves the document type', (target: FakeTarget) => target.types.setValue([typeWith([])])],
    ])('loses the message when %s, on the screen and after its tab was closed', async (_, change) => {
      for (const isClosed of [false, true]) {
        const { target, field } = shown();
        await isValid(target);
        expect(target.messages).toHaveLength(1);
        if (isClosed) {
          field.leave();
        }

        change(target);

        expect(target.messages).toEqual([]);
        expect(await isValid(target)).toBe(true);
      }
    });

    it('loses the message when it is hidden by its own condition', async () => {
      const rules = rulesWith({ buttonTextKey: { mandatoryWhen: [isOn('toggle')], showWhen: [isOn('visible')] } });
      const { feature, target } = shown();
      target.change('visible', true);
      apply(feature, rules, target);
      await isValid(target);
      expect(target.messages).toHaveLength(1);

      target.change('visible', false);

      expect(target.messages).toEqual([]);
    });

    it.each([
      ['the next document', (feature: MandatoryWhenFeature, target: FakeTarget) => apply(feature, buttonText, target)],
      ['other rules', (feature: MandatoryWhenFeature, target: FakeTarget) => apply(feature, undefined, target)],
      ['the end of the feature', (feature: MandatoryWhenFeature) => feature.stop()],
    ])('loses the message with %s, also when that comes while Umbraco validates', async (_, change) => {
      const { feature, target } = shown();
      await isValid(target);
      expect(target.messages).toHaveLength(1);
      change(feature, target);
      expect(target.messages).toEqual([]);

      const during = shown();
      const validating = isValid(during.target);
      change(during.feature, during.target);
      await validating;
      await settled();

      expect(during.target.messages).toEqual([]);
    });

    it.each([
      ['is filled', (target: FakeTarget) => target.change('buttonText', 'Read more')],
      ['becomes optional', (target: FakeTarget) => target.change('toggle', false)],
    ])('gets no message when it %s while Umbraco validates', async (_, change) => {
      const { target } = shown();

      const validating = isValid(target);
      change(target);

      expect(await validating).toBe(true);
      expect(target.messages).toEqual([]);
    });

    it('is judged in the languages that are validated', async () => {
      const { target } = shown(varyingButtonText, 'da');

      expect(await isValidIn(target, [variant('en-US')])).toBe(true);
      expect(await isValidIn(target, [variant('da')])).toBe(false);

      expect(target.messages.map(({ path }) => path)).toEqual([pathOf('buttonText', 'da')]);
    });

    it('is left to its editor and the server in a block', async () => {
      const { feature } = setup();
      const target = new FakeTarget('content');
      target.change('toggle', true);
      apply(feature, buttonText, target);
      show(feature, 'buttonText', null, 'content');

      await isValid(target);

      expect(target.messages).toEqual([]);
    });

    it('hears nothing more after Umbraco destroyed the validation', async () => {
      const { feature, target } = shown();

      const validating = isValid(target);
      target.validation!.destroy();
      feature.destroy();

      await expect(validating).resolves.toBe(false);
    });
  });

  // Umbraco keeps the message of an editor that leaves the screen, and only that editor would remove it.
  describe.each(['document', 'content', 'settings'] as const)('the message Umbraco left in the %s', (part) => {
    /** The field was on the screen and refused, and its tab is closed. */
    const left = (body = 'Empty', rules = buttonText, culture: string | null = null) => {
      const { feature } = setup(['da']);
      const target = new FakeTarget(part);
      target.change('toggle', true, culture);
      apply(feature, rules, target);
      const field = show(feature, 'buttonText', culture, part);
      target.validation!.messages.addMessage('client', pathOf('buttonText', culture), body);

      return { feature, target, field };
    };

    it('goes when the condition stops', () => {
      const { target, field } = left();
      target.validation!.messages.addMessage('client', pathOf('summary'), 'Empty');
      field.leave();
      expect(target.messages).toHaveLength(2);

      target.change('toggle', false);

      expect(target.messages.map(({ path }) => path)).toEqual([pathOf('summary')]);
    });

    it('goes in the language of a property that varies', () => {
      const { target, field } = left('Empty', varyingButtonText, 'da');
      target.validation!.messages.addMessage('client', pathOf('buttonText', 'en-US'), 'Empty');
      field.leave();

      target.change('toggle', false, 'da');

      expect(target.messages.map(({ path }) => path)).toEqual([pathOf('buttonText', 'en-US')]);
    });

    it('stays while the field is on the screen, whose editor removes it', () => {
      const { target } = left();

      target.change('toggle', false);

      expect(target.messages).toHaveLength(1);
    });

    it('goes when the field leaves the screen before its editor removed it', () => {
      const { target, field } = left();

      target.change('toggle', false);
      field.leave();

      expect(target.messages).toEqual([]);
    });

    it('stays when only the tab changes', () => {
      const { target, field } = left();

      field.leave();

      expect(target.messages).toHaveLength(1);
    });

    it('stays when the tab changes after the condition stopped and holds again', () => {
      const { target, field } = left();
      target.change('toggle', false);
      target.change('toggle', true);

      field.leave();

      expect(target.messages).toHaveLength(1);
    });

    it('stays when the tab changes on the next document', () => {
      const { feature, target, field } = left();
      target.change('toggle', false);
      apply(feature, buttonText, target);

      field.leave();

      expect(target.messages).toHaveLength(1);
    });

    // Every editor has its own text for a missing value and its own idea of missing, so ours cannot tell which message
    // is about that. One kept too long makes the page unpublishable; for one removed too many the server still refuses.
    it.each([
      ['a rich text that was cleared', { markup: '<p></p>' }, 'Value is required'],
      ['a toggle that is off', false, '#validation_invalidFalse'],
      ['an editor with its own text', { chosen: null }, 'Pick one'],
      ['a text that is too long', 'A very long text', 'Too long'],
    ])('goes whatever it says and whatever the value is: %s', (_, value, body) => {
      const { target, field } = left(body);
      target.change('buttonText', value);
      field.leave();

      target.change('toggle', false);

      expect(target.messages).toEqual([]);
    });

    it('stays when the document type itself makes the property mandatory', () => {
      const { target, field } = left();
      target.types.setValue([typeWith(['buttonText'], { mandatory: true })]);
      field.leave();

      target.change('toggle', false);

      expect(target.messages).toHaveLength(1);
    });
  });

  it('Umbraco\'s message stays when the document type makes the property mandatory after the condition stopped', () => {
    const { feature } = setup();
    const target = new FakeTarget();
    target.change('toggle', true);
    apply(feature, buttonText, target);
    const field = show(feature);
    target.validation!.messages.addMessage('client', pathOf('buttonText'), 'Empty');
    target.change('toggle', false);

    target.types.setValue([typeWith(['buttonText'], { mandatory: true })]);
    field.leave();

    expect(target.messages).toHaveLength(1);
  });

  it('a field in the settings of a block does not keep the message of its namesake in the content', () => {
    const { feature } = setup();
    const content = new FakeTarget('content');
    content.change('toggle', true);
    apply(feature, buttonText, content);
    show(feature, 'buttonText', null, 'content').leave();
    show(feature, 'buttonText', null, 'settings');
    content.validation!.messages.addMessage('client', pathOf('buttonText'), 'Empty');

    content.change('toggle', false);

    expect(content.messages).toEqual([]);
  });

  // A dialog never asks the server again and cannot be submitted with a message, so nothing else would remove it.
  describe.each(['document', 'content', 'settings'] as const)("the server's message in the %s", (part) => {
    const refused = (rules = buttonText, culture: string | null = null) => {
      const { feature } = setup(['da']);
      const target = new FakeTarget(part);
      target.change('toggle', true, culture);
      apply(feature, rules, target);
      target.validation!.messages.addMessage('server', pathOf('buttonText', culture), 'Refused');

      return { feature, target };
    };

    it.each([
      ['on the screen', true],
      ['not on the screen', false],
    ])('goes when the condition stops, with the field %s', (_, isOnScreen) => {
      const { feature, target } = refused();
      if (isOnScreen) {
        show(feature, 'buttonText', null, part);
      }

      target.change('toggle', false);

      expect(target.messages).toEqual([]);
    });

    it('goes when the property is hidden by its own condition', () => {
      const rules = rulesWith({ buttonTextKey: { mandatoryWhen: [isOn('toggle')], showWhen: [isOn('visible')] } });
      const { feature } = setup();
      const target = new FakeTarget(part);
      target.change('toggle', true);
      target.change('visible', true);
      apply(feature, rules, target);
      target.validation!.messages.addMessage('server', pathOf('buttonText'), 'Refused');

      target.change('visible', false);

      expect(target.messages).toEqual([]);
    });

    it('goes in the language of a property that varies, and stays in another', () => {
      const { target } = refused(varyingButtonText, 'da');
      target.validation!.messages.addMessage('server', pathOf('buttonText', 'en-US'), 'Refused');

      target.change('toggle', false, 'da');

      expect(target.messages.map(({ path }) => path)).toEqual([pathOf('buttonText', 'en-US')]);
    });

    it('goes alone: a nested block, another property and another type of message keep theirs', () => {
      const { target } = refused();
      const nested = `${pathOf('buttonText')}.contentData[0].values[0].value`;
      target.validation!.messages.addMessage('server', nested, 'Refused');
      target.validation!.messages.addMessage('server', pathOf('summary'), 'Refused');
      target.validation!.messages.addMessage('config', pathOf('buttonText'), 'Other');

      target.change('toggle', false);

      expect(target.messages.map(({ type, path }) => [type, path])).toEqual([
        ['server', nested],
        ['server', pathOf('summary')],
        ['config', pathOf('buttonText')],
      ]);
    });

    it('stays when the document type itself makes the property mandatory', () => {
      const { target } = refused();
      target.types.setValue([typeWith(['buttonText'], { mandatory: true })]);

      target.change('toggle', false);

      expect(target.messages).toHaveLength(1);
    });

    it('stays when it came after the condition stopped, also when the tab changes', () => {
      const { feature, target } = refused();
      const field = show(feature, 'buttonText', null, part);
      target.change('toggle', false);
      target.validation!.messages.addMessage('server', pathOf('buttonText'), 'Too long');

      target.change('toggle', '0');
      field.leave();

      expect(target.messages.map(({ body }) => body)).toEqual(['Too long']);
    });
  });

  describe.each(['content', 'settings'] as const)('the copy on the page of a message in the %s of a block', (part) => {
    const blockPath = `$.${part}Data[?(@.key == 'block')]`;

    // An inline block of Umbraco 17.4 reports at every change, a block in a dialog when it is submitted.
    it.each([
      ['reports at every change', (block: UmbValidationController) => block.autoReport(), () => {}],
      ['reports when it is submitted', () => {}, (block: UmbValidationController) => block.report()],
    ])('goes with it when the block %s', async (_, start, submit) => {
      const { feature } = setup(['da']);
      const page = new UmbValidationController(host);
      const target = new FakeTarget(part);
      const block = target.validation!;
      block.inheritFrom(page, blockPath);
      start(block);
      const addValidator = vi.spyOn(block, 'addValidator');
      page.messages.addMessage('client', '$.other', 'Too long');
      target.change('toggle', true);
      apply(feature, buttonText, target);
      const { leave } = show(feature, 'buttonText', null, part);
      block.messages.addMessage('client', pathOf('buttonText'), 'Empty');
      submit(block);
      leave();
      expect(page.messages.getMessages().map(({ path }) => path)).toEqual([
        '$.other',
        pathOf('buttonText').replace('$', () => blockPath),
      ]);

      target.change('toggle', false);
      submit(block);

      expect(page.messages.getMessages().map(({ path }) => path)).toEqual(['$.other']);
      expect(addValidator).not.toHaveBeenCalled();
    });
  });

  describe('other rules', () => {
    it.each([
      ['those of another document', rulesWith({ summaryKey: { mandatoryWhen: [isOn('toggle')] } })],
      ['the same ones for another document', buttonText],
      ['none', undefined],
    ])('%s take every message away', async (_, rules) => {
      const { feature } = setup();
      const target = new FakeTarget();
      target.change('toggle', true);
      apply(feature, buttonText, target);
      await isValid(target);
      expect(target.messages).toHaveLength(1);

      apply(feature, rules, target);

      expect(target.messages).toEqual([]);
    });

    it.each([
      ['other rules', rulesWith({ summaryKey: { mandatoryWhen: [isOn('toggle')] } })],
      ['no rules', undefined],
    ])('%s make the old property optional, and its trigger is no longer followed', (_, rules) => {
      const { feature } = setup();
      const target = new FakeTarget();
      target.change('toggle', true);
      apply(feature, buttonText, target);
      const { heard } = show(feature);

      apply(feature, rules, target);
      target.change('toggle', false);
      target.change('toggle', true);

      expect(heard).toEqual([true, false]);
    });

    it('adds one validator, once Umbraco has a validation', () => {
      const { feature } = setup();
      const target = new FakeTarget();
      const { validation } = target;
      const addValidator = vi.spyOn(validation!, 'addValidator');
      target.validation = undefined;
      apply(feature, buttonText, target);

      target.validation = validation;
      apply(feature, undefined, target);
      apply(feature, buttonText, target);

      expect(addValidator).toHaveBeenCalledTimes(1);
    });
  });

  it.each([
    ['stop', (feature: MandatoryWhenFeature) => feature.stop()],
    ['destroy', (feature: MandatoryWhenFeature) => feature.destroy()],
  ])('%s takes everything back and follows nothing any more', async (_, end) => {
    const { feature, languages } = setup();
    const target = new FakeTarget();
    target.change('toggle', true);
    apply(feature, buttonText, target);
    const { heard, leave } = show(feature);
    leave();
    await isValid(target);
    expect(target.messages).toHaveLength(1);
    const visible = show(feature, 'buttonText');
    const getValue = vi.spyOn(target, 'getValue');

    end(feature);
    getValue.mockClear();
    target.change('toggle', false);
    target.change('toggle', true);
    languages.setValue(['da']);

    expect(heard).toEqual([true]);
    expect(visible.heard).toEqual([true, false]);
    expect(target.messages).toEqual([]);
    expect(await isValid(target)).toBe(true);
    expect(getValue).not.toHaveBeenCalled();
  });

  it('ends without an error when Umbraco destroyed the validation first', () => {
    const { feature } = setup();
    const target = new FakeTarget();
    target.change('toggle', true);
    apply(feature, buttonText, target);

    target.validation!.destroy();

    expect(() => target.change('toggle', false)).not.toThrow();
    expect(() => feature.destroy()).not.toThrow();
  });
});
