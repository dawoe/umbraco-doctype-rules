import { describe, expect, it, vi } from 'vitest';
import { createObservablePart, UmbArrayState } from '@umbraco-cms/backoffice/observable-api';
import type { EffectiveConditionModel } from '../api/index.js';
import type { PropertyRuleDecision } from '../effective/property-rule-applier.js';
import type { EffectiveRules } from '../rules/types.js';
import { ShowWhenFeature, type ShowWhenTarget } from './show-when-feature.js';

type Value = { alias: string; culture: string | null; value: unknown };

const keyOf = (value: Value) => `${value.alias}|${value.culture}`;

/** A page or a part of a block, with values behind it as Umbraco keeps them. */
class FakeTarget implements ShowWhenTarget {
  #values = new UmbArrayState<Value>([], keyOf);
  readonly set = vi.fn<(feature: string, decisions: PropertyRuleDecision[]) => void>();
  readonly applier = { set: this.set };
  readonly part: ShowWhenTarget['part'];

  constructor(part: ShowWhenTarget['part'] = 'document') {
    this.part = part;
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
  /** The decisions that apply now. */
  get decisions() {
    return this.set.mock.lastCall?.[1];
  }

  #find(values: Value[], alias: string, culture: string | null = null) {
    return values.find((value) => value.alias === alias && value.culture === culture)?.value;
  }
}

const isOn = (triggerAlias: string, more: Partial<EffectiveConditionModel> = {}): EffectiveConditionModel => ({
  triggerAlias,
  kind: 'boolean',
  comparison: 'equals',
  value: 'true',
  ...more,
});

const rulesWith = (showWhen: Record<string, EffectiveConditionModel[] | null | undefined>): EffectiveRules => ({
  documentTypeKey: 'type',
  document: {},
  properties: Object.fromEntries(Object.entries(showWhen).map(([key, conditions]) => [key, { showWhen: conditions }])),
  containers: {},
});

const setup = (cultures: string[] = []) => {
  const languages = new UmbArrayState<string>(cultures, (culture) => culture);

  return { languages, feature: new ShowWhenFeature(languages.asObservable()) };
};

const varying = { variesByCulture: true, triggerVariesByCulture: true };

describe('show when feature', () => {
  it('hides the property before apply returns and follows the toggle', () => {
    const { feature } = setup();
    const target = new FakeTarget();
    target.change('toggle', false);

    feature.apply(rulesWith({ summary: [isOn('toggle')] }), target);
    // Once, however many values it follows.
    expect(target.set.mock.calls).toEqual([['ShowWhen', [{ propertyKey: 'summary', view: false }]]]);

    target.change('toggle', true);
    expect(target.set).toHaveBeenLastCalledWith('ShowWhen', []);
    target.change('toggle', false);
    expect(target.decisions).toEqual([{ propertyKey: 'summary', view: false }]);
  });

  it('calls set once in apply with several triggers and languages', () => {
    const { feature } = setup(['en-US', 'da']);
    const target = new FakeTarget();

    feature.apply(rulesWith({ a: [isOn('one', varying)], b: [isOn('two', varying)], c: [isOn('three')] }), target);

    expect(target.set).toHaveBeenCalledTimes(1);
    expect(target.decisions).toHaveLength(5);
  });

  it('takes a trigger without a value for a toggle that is off', () => {
    const { feature } = setup();
    const target = new FakeTarget();

    feature.apply(rulesWith({ whenOn: [isOn('toggle')], whenOff: [isOn('toggle', { value: 'false' })] }), target);

    expect(target.decisions).toEqual([{ propertyKey: 'whenOn', view: false }]);
  });

  it('compares text without case and surrounding white space', () => {
    const { feature } = setup();
    const target = new FakeTarget();
    target.change('text', ' ABC ');

    feature.apply(rulesWith({ summary: [{ triggerAlias: 'text', kind: 'text', comparison: 'equals', value: 'abc' }] }), target);
    expect(target.decisions).toEqual([]);

    target.change('text', 'abcd');
    expect(target.decisions).toEqual([{ propertyKey: 'summary', view: false }]);
  });

  it('shows the property only when all its conditions hold', () => {
    const { feature } = setup();
    const target = new FakeTarget();
    target.change('one', true);

    feature.apply(rulesWith({ summary: [isOn('one'), isOn('two')] }), target);
    expect(target.decisions).toEqual([{ propertyKey: 'summary', view: false }]);

    target.change('two', true);
    expect(target.decisions).toEqual([]);
  });

  describe('on a page with languages', () => {
    it('decides per language, also for a language that is added later', () => {
      const { feature, languages } = setup(['en-US', 'da']);
      const target = new FakeTarget();
      target.change('toggle', true, 'en-US');

      feature.apply(rulesWith({ summary: [isOn('toggle', varying)] }), target);
      expect(target.decisions).toEqual([{ propertyKey: 'summary', culture: 'da', view: false }]);

      languages.appendOne('nl');
      expect(target.decisions).toEqual([
        { propertyKey: 'summary', culture: 'da', view: false },
        { propertyKey: 'summary', culture: 'nl', view: false },
      ]);

      target.change('toggle', true, 'nl');
      expect(target.decisions).toEqual([{ propertyKey: 'summary', culture: 'da', view: false }]);
    });

    it('decides again when the languages arrive after the rules', () => {
      const { feature, languages } = setup();
      const target = new FakeTarget();

      feature.apply(rulesWith({ summary: [isOn('toggle', varying)] }), target);
      expect(target.set).toHaveBeenCalledTimes(1);

      languages.setValue(['da']);
      expect(target.decisions).toEqual([{ propertyKey: 'summary', culture: 'da', view: false }]);
    });

    it('decides for every language when only the property varies', () => {
      const { feature } = setup(['en-US', 'da']);
      const target = new FakeTarget();

      feature.apply(rulesWith({ summary: [isOn('toggle', { variesByCulture: true })] }), target);
      expect(target.decisions).toEqual([
        { propertyKey: 'summary', culture: 'en-US', view: false },
        { propertyKey: 'summary', culture: 'da', view: false },
      ]);

      target.change('toggle', true);
      expect(target.decisions).toEqual([]);
    });
  });

  describe('in a block', () => {
    it('reads the language of the block and decides without one', () => {
      const { feature, languages } = setup(['da']);
      const target = new FakeTarget('content');
      target.change('toggle', true, 'da');
      target.change('toggle', false, 'en-US');

      feature.apply(rulesWith({ summary: [isOn('toggle', varying)] }), target);
      expect(target.decisions).toEqual([]);

      languages.setValue(['en-US']);
      expect(target.set.mock.lastCall).toEqual(['ShowWhen', [{ propertyKey: 'summary', view: false }]]);
      expect(target.decisions![0]).not.toHaveProperty('culture');
    });

    it('reads the invariant value when the block has no language', () => {
      const { feature } = setup();
      const target = new FakeTarget('settings');
      target.change('toggle', true);

      feature.apply(rulesWith({ summary: [isOn('toggle', varying)] }), target);
      expect(target.decisions).toEqual([]);

      target.change('toggle', false);
      expect(target.decisions).toEqual([{ propertyKey: 'summary', view: false }]);
    });

    it('reads the invariant value of a trigger that does not vary', () => {
      const { feature } = setup(['da']);
      const target = new FakeTarget('content');
      target.change('toggle', true);

      feature.apply(rulesWith({ summary: [isOn('toggle', { variesByCulture: true })] }), target);

      expect(target.decisions).toEqual([]);
    });

    it('keeps the content and the settings apart', () => {
      const { feature } = setup();
      const content = new FakeTarget('content');
      const settings = new FakeTarget('settings');
      feature.apply(rulesWith({ summary: [isOn('toggle')] }), content);
      feature.apply(rulesWith({ colour: [isOn('toggle')] }), settings);

      content.change('toggle', true);

      expect(content.decisions).toEqual([]);
      expect(settings.set).toHaveBeenCalledTimes(1);
      expect(settings.decisions).toEqual([{ propertyKey: 'colour', view: false }]);

      feature.apply(undefined, content);
      settings.change('toggle', true);
      expect(settings.decisions).toEqual([]);
    });
  });

  it.each([
    ['no properties', rulesWith({})],
    ['no showWhen', rulesWith({ summary: undefined, body: null })],
    ['an empty showWhen', rulesWith({ summary: [] })],
  ])('takes everything away for rules with %s', (_, rules) => {
    const { feature } = setup();
    const target = new FakeTarget();

    feature.apply(rules, target);

    expect(target.set.mock.calls).toEqual([['ShowWhen', []]]);
  });

  it('takes everything away when the rules go, and follows nothing any more', () => {
    const { feature, languages } = setup(['en-US']);
    const target = new FakeTarget();
    feature.apply(rulesWith({ summary: [isOn('toggle')] }), target);

    feature.apply(undefined, target);
    expect(target.set).toHaveBeenLastCalledWith('ShowWhen', []);

    target.set.mockClear();
    target.change('toggle', true);
    languages.appendOne('da');
    expect(target.set).not.toHaveBeenCalled();
  });

  it('follows only the triggers of the last rules', () => {
    const { feature } = setup();
    const target = new FakeTarget();
    feature.apply(rulesWith({ summary: [isOn('old')] }), target);
    feature.apply(rulesWith({ summary: [isOn('new')] }), target);
    target.set.mockClear();

    target.change('old', true);
    expect(target.set).not.toHaveBeenCalled();

    target.change('new', true);
    expect(target.decisions).toEqual([]);
  });

  it('decides the same when the same value comes again', () => {
    const { feature } = setup();
    const target = new FakeTarget();
    // The values of the fake drop an equal value, so this one is sent by hand.
    const send: Array<() => void> = [];
    target.observeValue = () =>
      ({
        subscribe: (callback: (value: unknown) => void) => {
          send.push(() => callback(false));
          callback(false);
          return { unsubscribe: () => {} };
        },
      }) as never;
    feature.apply(rulesWith({ summary: [isOn('toggle')] }), target);
    expect(send).toHaveLength(1);

    send[0]!();

    const hidden = ['ShowWhen', [{ propertyKey: 'summary', view: false }]];
    expect(target.set.mock.calls).toEqual([hidden, hidden]);
  });

  it('calls nothing in destroy and after it', () => {
    const { feature, languages } = setup();
    const target = new FakeTarget();
    feature.apply(rulesWith({ summary: [isOn('toggle')] }), target);
    target.set.mockClear();

    feature.destroy();
    target.change('toggle', true);
    languages.setValue(['da']);

    expect(target.set).not.toHaveBeenCalled();
  });

  it('follows the value of a trigger that is hidden itself', () => {
    const { feature } = setup();
    const target = new FakeTarget();
    target.change('a', false);
    target.change('b', true);

    feature.apply(rulesWith({ b: [isOn('a')], c: [isOn('b')] }), target);
    expect(target.decisions).toEqual([{ propertyKey: 'b', view: false }]);

    target.change('b', false);
    expect(target.decisions).toEqual([
      { propertyKey: 'b', view: false },
      { propertyKey: 'c', view: false },
    ]);
  });
});
