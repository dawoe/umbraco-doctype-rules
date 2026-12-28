import { describe, expect, it, vi } from 'vitest';
import type { EffectiveRules } from '../rules/types.js';
import { ContentTypeRulesSource } from './content-type-rules-source.js';

const rulesOf = (key: string): EffectiveRules => ({ documentTypeKey: key, document: {}, properties: {}, containers: {} });

describe('ContentTypeRulesSource', () => {
  it('keeps a loaded answer', async () => {
    const forContentType = vi.fn(async (unique: string) => rulesOf(unique));
    const source = new ContentTypeRulesSource(forContentType);

    expect(source.get('a')).toBeUndefined();
    await source.load(['a']);
    await source.load(['a']);

    expect(source.get('a')).toEqual(rulesOf('a'));
    expect(forContentType.mock.calls).toEqual([['a']]);
  });

  it('asks again after a failed one', async () => {
    const forContentType = vi.fn(async (unique: string): Promise<EffectiveRules | undefined> => rulesOf(unique));
    forContentType.mockResolvedValueOnce(undefined);
    const source = new ContentTypeRulesSource(forContentType);

    await source.load(['a']);
    expect(source.get('a')).toBeUndefined();
    await source.load(['a']);

    expect(source.get('a')).toEqual(rulesOf('a'));
  });

  it('forgets everything on reset, also an answer that is still on its way', async () => {
    const source = new ContentTypeRulesSource(async (unique) => rulesOf(unique));
    await source.load(['a']);
    const loading = source.load(['b']);

    source.reset();
    await loading;

    expect(source.get('a')).toBeUndefined();
    expect(source.get('b')).toBeUndefined();
  });
});
