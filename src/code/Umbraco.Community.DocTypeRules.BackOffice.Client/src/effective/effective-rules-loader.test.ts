import { describe, expect, it, vi } from 'vitest';
import type { EffectiveRules } from '../rules/types.js';
import { EffectiveRulesLoader } from './effective-rules-loader.js';

const rulesOf = (key: string): EffectiveRules => ({ documentTypeKey: key, document: { of: key }, properties: {}, containers: {} });

const loader = () => {
  const request = vi.fn(async (uniques: string[]): Promise<EffectiveRules[] | undefined> => uniques.map(rulesOf));
  const warn = vi.fn();
  return { request, warn, subject: new EffectiveRulesLoader(request, warn) };
};

describe('EffectiveRulesLoader', () => {
  it('requests several uniques in one call', async () => {
    const { request, subject } = loader();

    await subject.load(['a', 'b', 'a']);

    expect(request.mock.calls).toEqual([[['a', 'b']]]);
    expect(subject.get('a')).toEqual(rulesOf('a'));
    expect(subject.get('b')).toEqual(rulesOf('b'));
  });

  it('requests only the uniques it does not have', async () => {
    const { request, subject } = loader();

    await subject.load(['a']);
    await subject.load(['a', 'b']);
    await subject.load(['b', 'a']);

    expect(request.mock.calls).toEqual([[['a']], [['b']]]);
  });

  it('does not request a unique twice while its answer is on the way, and both callers wait for it', async () => {
    const { request, subject } = loader();

    const first = subject.load(['a']);
    await subject.load(['a']);

    expect(subject.get('a')).toEqual(rulesOf('a'));
    await first;
    expect(request).toHaveBeenCalledTimes(1);
  });

  it('keeps an empty set for a document type the server left out of its answer', async () => {
    const { request, warn, subject } = loader();
    request.mockResolvedValueOnce([]);

    await subject.load(['gone']);

    expect(subject.get('gone')).toEqual({ documentTypeKey: 'gone', document: {}, properties: {}, containers: {} });
    expect(warn).not.toHaveBeenCalled();
  });

  it('requests everything again after a reset', async () => {
    const { request, subject } = loader();
    await subject.load(['a']);

    subject.reset();

    expect(subject.get('a')).toBeUndefined();
    await subject.load(['a']);
    expect(request).toHaveBeenCalledTimes(2);
  });

  it('drops an answer that arrives after a reset', async () => {
    const { subject } = loader();
    const late = subject.load(['a']);

    subject.reset();
    await late;

    expect(subject.get('a')).toBeUndefined();
  });

  it('leaves the entry undefined when the request fails, warns once and retries on a later load', async () => {
    const { request, warn, subject } = loader();
    request.mockResolvedValueOnce(undefined);

    await Promise.all([subject.load(['a', 'b']), subject.load(['a'])]);

    expect(subject.get('a')).toBeUndefined();
    expect(warn).toHaveBeenCalledTimes(1);

    await subject.load(['a']);

    expect(request).toHaveBeenCalledTimes(2);
    expect(subject.get('a')).toEqual(rulesOf('a'));
  });

  it('forget_makes_the_next_load_ask_again', async () => {
    const { request, subject } = loader();
    await subject.load(['a', 'b']);

    subject.forget('a');

    expect(subject.get('a')).toBeUndefined();
    expect(subject.get('b')).toEqual(rulesOf('b'));
    await subject.load(['a', 'b']);
    expect(request.mock.calls).toEqual([[['a', 'b']], [['a']]]);
    expect(subject.get('a')).toEqual(rulesOf('a'));
  });

  it('forget_drops_an_answer_that_is_on_its_way', async () => {
    const { request, subject } = loader();
    const answers: Array<(items: EffectiveRules[]) => void> = [];
    request.mockImplementation(() => new Promise((resolve) => answers.push(resolve)));
    const old = subject.load(['a', 'b']);

    subject.forget('a');
    const fresh = subject.load(['a']);
    const newer = { ...rulesOf('a'), document: { of: 'newer' } };
    answers[1]([newer]);
    await fresh;
    answers[0]([rulesOf('a'), rulesOf('b')]);
    await old;

    expect(subject.get('a')).toEqual(newer);
    expect(subject.get('b')).toEqual(rulesOf('b'));
  });

  it('keeps nothing of a forgotten answer that nothing asked for again', async () => {
    const { subject } = loader();
    const late = subject.load(['a']);

    subject.forget('a');
    await late;

    expect(subject.get('a')).toBeUndefined();
  });
});
