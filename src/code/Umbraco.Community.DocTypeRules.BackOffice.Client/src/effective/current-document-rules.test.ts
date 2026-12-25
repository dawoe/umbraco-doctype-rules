import { describe, expect, it, vi } from 'vitest';
import type { EffectiveRules } from '../rules/types.js';
import { CurrentDocumentRules, type CurrentRules } from './current-document-rules.js';
import { EffectiveRulesLoader } from './effective-rules-loader.js';

const rulesOf = (key: string): EffectiveRules => ({ documentTypeKey: key, document: { of: key }, properties: {}, containers: {} });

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
  const warn = vi.fn();
  const loader = new EffectiveRulesLoader(request, warn);
  const subject = new CurrentDocumentRules(loader, (state) => published.push(state), warn);
  const answer = (key: string) => answers.get(key)!();
  const fail = (key: string) => answers.get(key)!(true);

  return { request, warn, subject, published, answer, fail, state: () => published.at(-1) };
};

const none = { rules: undefined, loadFailed: false };
const loaded = (key: string) => ({ rules: rulesOf(key), loadFailed: false });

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
    subject.onApply(callback);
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

    subject.onApply(callback);

    expect(callback.mock.calls).toEqual([[rulesOf('a')]]);
  });

  it('stops calling a callback that unsubscribed', async () => {
    const { subject, answer } = setup();
    const callback = vi.fn();
    const unsubscribe = subject.onApply(callback);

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
    subject.onApply(other);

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
    subject.onApply(callback);
    void subject.show('a');
    callback.mockClear();

    subject.destroy();
    await answer('a');

    expect(callback).not.toHaveBeenCalled();
    expect(published).not.toContainEqual(loaded('a'));
  });
});
