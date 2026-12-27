import { describe, expect, it, vi } from 'vitest';
import type { EffectiveRules } from '../rules/types.js';
import { CurrentDocumentRules, documentTypeOf, type ApplyEffectiveRules, type CurrentRules } from './current-document-rules.js';
import { EffectiveRulesLoader } from './effective-rules-loader.js';
import type { EffectiveRulesTarget } from './effective-rules-target.js';

const rulesOf = (key: string): EffectiveRules => ({ documentTypeKey: key, document: { of: key }, properties: {}, containers: {} });

/** A target that writes down what is asked of its applier. */
const targetWith = (log: string[] = []) => {
  const applier = {
    useRules: (rules?: EffectiveRules) => log.push(`useRules ${rules?.documentTypeKey ?? 'none'}`),
    hold: () => log.push('hold'),
    release: () => log.push('release'),
    destroy: () => log.push('destroy'),
  };

  return { applier } as unknown as EffectiveRulesTarget;
};

/** A subject whose requests stay open until the test answers them. */
const setup = () => {
  const answers = new Map<string, (failed?: boolean) => Promise<void>>();
  const request = vi.fn(
    ([key]: string[]) =>
      new Promise<EffectiveRules[] | undefined>((resolve) => {
        answers.set(key, async (failed) => {
          resolve(failed ? undefined : [rulesOf(key)]);
          await new Promise((done) => setTimeout(done));
        });
      }),
  );
  const published: CurrentRules[] = [];
  /** What happened, in order. */
  const log: string[] = [];
  const warn = vi.fn();
  const loader = new EffectiveRulesLoader(request, warn);
  const subject = new CurrentDocumentRules(loader, (state) => {
    published.push(state);
    log.push(`publish ${state.rules?.documentTypeKey ?? (state.loadFailed ? 'failed' : 'none')}`);
  }, warn);
  const target = targetWith(log);
  subject.useTarget(target);
  const logged: ApplyEffectiveRules = (rules) => log.push(`callback ${rules?.documentTypeKey ?? 'none'}`);
  const answer = (key: string) => answers.get(key)!();
  const fail = (key: string) => answers.get(key)!(true);

  return { request, warn, subject, published, target, log, logged, answer, fail, state: () => published.at(-1) };
};

const none = { rules: undefined, loadFailed: false };
const loaded = (key: string) => ({ rules: rulesOf(key), loadFailed: false });

describe('documentTypeOf', () => {
  const data = { unique: 'doc', documentType: { unique: 'a' } };

  it.each([
    ['the type of the data of the open document', 'doc', data, undefined, 'a'],
    ['the type of the data, not that of the structure', 'doc', data, { unique: 'b' }, 'a'],
    ['nothing for data of another document, also when the structure has a type', 'other', data, { unique: 'b' }, undefined],
    ['the type of the structure while there is no data', 'doc', undefined, { unique: 'b' }, 'b'],
    ['nothing without data and structure', 'doc', undefined, undefined, undefined],
  ])('gives %s', (_, unique, current, ownerContentType, expected) => {
    expect(documentTypeOf(unique, current, ownerContentType)).toBe(expected);
  });
});

describe('CurrentDocumentRules', () => {
  it('has no rules while loading and the rules of the type once loaded', async () => {
    const { subject, state, answer } = setup();

    void subject.show('a');
    expect(state()).toEqual(none);
    await answer('a');

    expect(state()).toEqual(loaded('a'));
  });

  it('has no rules while there is no document type', async () => {
    const { subject, request, state, answer } = setup();
    void subject.show('a');
    await answer('a');

    void subject.show(undefined);

    expect(state()).toEqual(none);
    expect(request).toHaveBeenCalledTimes(1);
  });

  it('drops the late answer for a type that is no longer current', async () => {
    const { subject, published, state, answer } = setup();
    void subject.show('a');
    void subject.show('b');
    await answer('b');

    await answer('a');

    expect(state()).toEqual(loaded('b'));
    expect(published).not.toContainEqual(loaded('a'));
  });

  it('ends with the rules of the current type after switching back and forth', async () => {
    const { subject, request, state, answer } = setup();
    void subject.show('a');
    void subject.show('b');
    void subject.show('a');

    await answer('a');
    await answer('b');

    expect(state()).toEqual(loaded('a'));
    expect(request).toHaveBeenCalledTimes(2);
  });

  it('has no rules and the failed flag after a failed load, with one warning', async () => {
    const { subject, warn, state, fail } = setup();
    void subject.show('a');

    await fail('a');

    expect(state()).toEqual({ rules: undefined, loadFailed: true });
    expect(warn).toHaveBeenCalledTimes(1);
  });

  it('retries, and clears the failed flag, on a later change', async () => {
    const { subject, request, state, answer, fail } = setup();
    void subject.show('a');
    await fail('a');

    void subject.show('a');
    expect(state()).toEqual(none);
    await answer('a');

    expect(state()).toEqual(loaded('a'));
    expect(request).toHaveBeenCalledTimes(2);
  });

  it('runs the callbacks after every change and every successful load', async () => {
    const { subject, answer, fail } = setup();
    const callback = vi.fn();
    subject.onApply((rules) => callback(rules));
    expect(callback).not.toHaveBeenCalled();

    void subject.show('a');
    await answer('a');
    void subject.show('b');
    await fail('b');
    void subject.show('a');

    expect(callback.mock.calls).toEqual([[undefined], [rulesOf('a')], [undefined], [rulesOf('a')]]);
  });

  it('calls a callback that registers after the load immediately', async () => {
    const { subject, answer } = setup();
    void subject.show('a');
    await answer('a');
    const callback = vi.fn();

    subject.onApply((rules) => callback(rules));

    expect(callback.mock.calls).toEqual([[rulesOf('a')]]);
  });

  it('stops calling a callback that unsubscribed', async () => {
    const { subject, answer } = setup();
    const callback = vi.fn();
    const unsubscribe = subject.onApply((rules) => callback(rules));

    unsubscribe();
    void subject.show('a');
    await answer('a');

    expect(callback).not.toHaveBeenCalled();
  });

  it('keeps calling the other callbacks when one throws', async () => {
    const { subject, warn, answer } = setup();
    const other = vi.fn();
    subject.onApply(() => {
      throw new Error('broken feature');
    });
    subject.onApply((rules) => other(rules));

    void subject.show('a');
    await answer('a');

    expect(other.mock.calls).toEqual([[undefined], [rulesOf('a')]]);
    expect(warn).toHaveBeenCalled();
    const late = () => {
      throw new Error('broken feature');
    };
    expect(() => subject.onApply(late)).not.toThrow();
  });

  it('gives the rules of another document type on request, without changing the current ones', async () => {
    const { subject, state, answer } = setup();
    void subject.show('a');
    await answer('a');

    const element = subject.forContentType('element');
    await answer('element');

    expect(await element).toEqual(rulesOf('element'));
    expect(state()).toEqual(loaded('a'));
  });

  it('answers a failed request for another document type with undefined and does not flag the current one', async () => {
    const { subject, state, answer, fail } = setup();
    void subject.show('a');
    await answer('a');

    const element = subject.forContentType('element');
    await fail('element');

    expect(await element).toBeUndefined();
    expect(state()).toEqual(loaded('a'));
  });

  it('calls no callback and drops late answers after destroy', async () => {
    const { subject, published, answer } = setup();
    const callback = vi.fn();
    subject.onApply((rules) => callback(rules));
    void subject.show('a');
    callback.mockClear();

    subject.destroy();
    await answer('a');

    expect(callback).not.toHaveBeenCalled();
    expect(published).not.toContainEqual(loaded('a'));
  });

  it('gives the callback the rules and the target', async () => {
    const { subject, target, answer } = setup();
    const callback = vi.fn();
    subject.onApply(callback);

    void subject.show('a');
    await answer('a');

    expect(callback.mock.calls).toEqual([[undefined, target], [rulesOf('a'), target]]);
    expect(callback.mock.lastCall?.[1]).toBe(target);
  });

  it('runs no callback without a target', async () => {
    const { subject, state, answer } = setup();
    const callback = vi.fn();
    subject.useTarget(undefined);
    subject.onApply(callback);

    void subject.show('a');
    await answer('a');
    subject.onApply(callback);

    expect(state()).toEqual(loaded('a'));
    expect(callback).not.toHaveBeenCalled();
  });

  it('runs the callbacks when the target arrives after the rules', async () => {
    const { subject, log, logged, answer } = setup();
    subject.useTarget(undefined);
    subject.onApply(logged);
    void subject.show('a');
    await answer('a');
    log.length = 0;

    subject.useTarget(targetWith(log));

    expect(log).toEqual(['useRules a', 'callback a', 'release']);
  });

  it('holds a target that arrives while the rules load', async () => {
    const { subject, log, answer } = setup();
    subject.useTarget(undefined);
    void subject.show('a');
    log.length = 0;

    subject.useTarget(targetWith(log));
    expect(log).toEqual(['hold']);
    await answer('a');

    expect(log.at(-1)).toBe('release');
  });

  it('leaves a target alone while there is no document type', () => {
    const { subject, log } = setup();
    log.length = 0;
    const newLog: string[] = [];

    subject.useTarget(targetWith(newLog));

    expect(log).toEqual(['destroy']);
    expect(newLog).toEqual([]);
  });

  it('holds while the rules load', () => {
    const { subject, log, logged } = setup();
    subject.onApply(logged);

    void subject.show('a');

    // Before the callbacks, which take away the decisions for the previous document.
    expect(log).toEqual(['release', 'hold', 'useRules none', 'publish none', 'callback none']);
  });

  it('releases after the callbacks ran', async () => {
    const { subject, log, logged, answer } = setup();
    subject.onApply(logged);
    void subject.show('a');
    log.length = 0;

    await answer('a');

    expect(log).toEqual(['useRules a', 'publish a', 'callback a', 'release']);
  });

  it('does not hold when the rules are known', async () => {
    const { subject, log, logged, answer } = setup();
    subject.onApply(logged);
    void subject.show('a');
    await answer('a');
    log.length = 0;

    void subject.show('a');

    expect(log).toEqual(['useRules a', 'publish a', 'callback a', 'release']);
  });

  it('releases when loading fails, without running a callback', async () => {
    const { subject, log, logged, fail } = setup();
    subject.onApply(logged);
    void subject.show('a');
    log.length = 0;

    await fail('a');

    expect(log).toEqual(['release', 'publish failed']);
  });

  it('releases when there is no document type', () => {
    const { subject, log, logged } = setup();
    subject.onApply(logged);
    void subject.show('a');
    log.length = 0;

    void subject.show(undefined);

    expect(log).toEqual(['useRules none', 'publish none', 'callback none', 'release']);
  });

  it('opening another document while loading drops the first answer and holds for the second', async () => {
    const { subject, log, logged, answer } = setup();
    subject.onApply(logged);
    void subject.show('a');
    log.length = 0;

    void subject.show('b');
    // `release` first: a wait that reached its limit starts again for the second document.
    expect(log.slice(0, 2)).toEqual(['release', 'hold']);
    log.length = 0;
    await answer('a');
    expect(log).toEqual([]);
    await answer('b');

    expect(log).toEqual(['useRules b', 'publish b', 'callback b', 'release']);
  });

  it('a throwing callback still releases', async () => {
    const { subject, log, answer } = setup();
    subject.onApply(() => {
      throw new Error('broken feature');
    });
    void subject.show('a');
    log.length = 0;

    await answer('a');

    expect(log.at(-1)).toBe('release');
  });

  it('keeps holding when a callback opens a document whose rules must be loaded', async () => {
    const { subject, log, answer } = setup();
    subject.onApply((rules) => {
      if (rules?.documentTypeKey === 'a') {
        void subject.show('b');
      }
    });
    void subject.show('a');

    await answer('a');

    expect(log.lastIndexOf('hold')).toBeGreaterThan(log.lastIndexOf('release'));
  });

  it('destroys the applier of a target that is replaced', () => {
    const { subject, log } = setup();

    subject.useTarget(undefined);

    expect(log).toEqual(['destroy']);
  });

  it('destroy destroys the applier', () => {
    const { subject, log } = setup();
    void subject.show('a');
    log.length = 0;

    subject.destroy();

    expect(log).toEqual(['destroy', 'publish none']);
  });

  it('ignores a target, a document type and an answer that arrive after destroy', async () => {
    const { subject, request, log, logged, answer } = setup();
    void subject.show('a');
    subject.destroy();
    log.length = 0;

    subject.onApply(logged);
    subject.useTarget(targetWith(log));
    void subject.show('b');
    await answer('a');

    expect(log).toEqual([]);
    expect(request).toHaveBeenCalledTimes(1);
  });
});
