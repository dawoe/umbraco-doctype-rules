import { describe, expect, it, vi } from 'vitest';
import { EFFECTIVE_RULES_BATCH_SIZE, loadEffectiveRules, loadProtectedTypes, loadRules, loadUserGroups, saveRules } from './rules.api.js';
import { emptyRuleSet, type RuleSet } from './types.js';

const unique = '0b2a5a10-1111-4222-8333-944455566677';

const rules = {
  schemaVersion: 1,
  document: { preventDelete: true, somethingNewer: { a: 1 } },
  properties: { p1: { readOnly: ['editor'] } },
  containers: {},
  futureSection: { kept: true },
} as RuleSet;

const warnings = [{ code: 'unknownProperty', message: 'Gone', propertyKey: null }];

const apiError = (status: number, detail?: string) => ({ status, message: 'Request error', problemDetails: { detail } });

const keys = (count: number) => Array.from({ length: count }, (_, index) => `key-${index}`);

const itemsFor = (uniques: Array<string>) =>
  uniques.map((key) => ({ documentTypeKey: key, document: {}, properties: {}, containers: {} }));

describe('emptyRuleSet', () => {
  it('returns a new set without any rules', () => {
    expect(emptyRuleSet()).toEqual({ schemaVersion: 1, document: {}, properties: {}, containers: {} });
    expect(emptyRuleSet().document).not.toBe(emptyRuleSet().document);
  });
});

describe('loadRules', () => {
  it('sends the unique and returns the rules with unknown members intact', async () => {
    const send = vi.fn().mockResolvedValue({ data: { rules, warnings } });

    const result = await loadRules(send, unique);

    expect(send).toHaveBeenCalledWith(unique);
    expect(result).toEqual({ kind: 'loaded', rules, warnings });
  });

  it('maps a 404 to notFound', async () => {
    const send = vi.fn().mockResolvedValue({ error: apiError(404) });

    expect(await loadRules(send, unique)).toEqual({ kind: 'notFound' });
  });

  it('maps another error status to error with the problem detail', async () => {
    const send = vi.fn().mockResolvedValue({ error: apiError(500, 'Broken') });

    expect(await loadRules(send, unique)).toEqual({ kind: 'error', message: 'Broken' });
  });

  it('maps a network error to error without throwing', async () => {
    const send = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'));

    expect(await loadRules(send, unique)).toEqual({ kind: 'error', message: 'Failed to fetch' });
  });

  it('maps an answer without a body to error', async () => {
    const send = vi.fn().mockResolvedValue({});

    expect(await loadRules(send, unique)).toEqual({ kind: 'error', message: 'Request failed' });
  });
});

describe('saveRules', () => {
  it('sends the unique and the body and returns the stored set', async () => {
    const stored = { ...rules, document: {} };
    const send = vi.fn().mockResolvedValue({ data: { rules: stored, warnings } });

    const result = await saveRules(send, unique, rules);

    expect(send).toHaveBeenCalledWith(unique, { rules });
    expect(result).toEqual({ kind: 'saved', rules: stored, warnings });
  });

  it('maps a 400 to invalid with the problem detail', async () => {
    const send = vi.fn().mockResolvedValue({ error: apiError(400, 'Unknown user group.') });

    expect(await saveRules(send, unique, rules)).toEqual({ kind: 'invalid', message: 'Unknown user group.' });
  });

  it('reads the detail of a raw problem details body', async () => {
    const send = vi.fn().mockResolvedValue({ error: { status: 400, title: 'Invalid rules', detail: 'Unknown user group.' } });

    expect(await saveRules(send, unique, rules)).toEqual({ kind: 'invalid', message: 'Unknown user group.' });
  });

  it('gives a 400 without a detail the error message', async () => {
    const send = vi.fn().mockResolvedValue({ error: apiError(400) });

    expect(await saveRules(send, unique, rules)).toEqual({ kind: 'invalid', message: 'Request error' });
  });

  it('maps a 404 to notFound', async () => {
    const send = vi.fn().mockResolvedValue({ error: apiError(404) });

    expect(await saveRules(send, unique, rules)).toEqual({ kind: 'notFound' });
  });

  it('maps a network error to error without throwing', async () => {
    const send = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'));

    expect(await saveRules(send, unique, rules)).toEqual({ kind: 'error', message: 'Failed to fetch' });
  });
});

describe('loadProtectedTypes', () => {
  it('returns the document types per rule', async () => {
    const send = async () => ({ data: { preventUnpublish: ['a'], preventDelete: ['a', 'b'] } });

    expect(await loadProtectedTypes(send)).toEqual({ preventUnpublish: new Set(['a']), preventDelete: new Set(['a', 'b']) });
  });

  it('returns undefined on an error, without throwing', async () => {
    expect(await loadProtectedTypes(async () => ({ error: apiError(500) }))).toBeUndefined();
    expect(await loadProtectedTypes(vi.fn().mockRejectedValue(new TypeError('Failed to fetch')))).toBeUndefined();
  });
});

describe('loadEffectiveRules', () => {
  const answer = () => vi.fn(async (uniques: Array<string>) => ({ data: { items: itemsFor(uniques) } }));

  it('accepts at most 40 keys per request', () => {
    expect(EFFECTIVE_RULES_BATCH_SIZE).toBe(40);
  });

  it('makes no call without keys', async () => {
    const send = answer();

    expect(await loadEffectiveRules(send, [])).toEqual([]);
    expect(send).not.toHaveBeenCalled();
  });

  it('asks for 40 keys in one call', async () => {
    const send = answer();

    const result = await loadEffectiveRules(send, keys(40));

    expect(send).toHaveBeenCalledTimes(1);
    expect(send).toHaveBeenCalledWith(keys(40));
    expect(result).toEqual(itemsFor(keys(40)));
  });

  it('splits 41 keys into calls of 40 and 1 and merges the answers', async () => {
    const send = answer();

    const result = await loadEffectiveRules(send, keys(41));

    expect(send.mock.calls).toEqual([[keys(41).slice(0, 40)], [['key-40']]]);
    expect(result).toEqual(itemsFor(keys(41)));
  });

  it('fails as a whole when a batch answers with an error', async () => {
    const send = answer();
    send.mockResolvedValueOnce({ data: { items: itemsFor(keys(40)) } });
    send.mockResolvedValueOnce({ error: apiError(500) } as never);

    expect(await loadEffectiveRules(send, keys(41))).toBeUndefined();
  });

  it('returns undefined on a network error without throwing', async () => {
    const send = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'));

    expect(await loadEffectiveRules(send, keys(1))).toBeUndefined();
  });
});

describe('loadUserGroups', () => {
  const groups = [{ alias: 'editor', name: 'Editors' }];

  it('returns the groups of the answer', async () => {
    const send = vi.fn().mockResolvedValue({ data: { items: groups } });

    expect(await loadUserGroups(send)).toEqual(groups);
  });

  it('returns undefined on an error status', async () => {
    const send = vi.fn().mockResolvedValue({ error: apiError(500) });

    expect(await loadUserGroups(send)).toBeUndefined();
  });

  it('returns undefined on a network error without throwing', async () => {
    const send = vi.fn().mockRejectedValue(new TypeError('Failed to fetch'));

    expect(await loadUserGroups(send)).toBeUndefined();
  });
});
