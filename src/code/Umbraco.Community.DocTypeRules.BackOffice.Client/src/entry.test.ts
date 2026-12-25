import { describe, expect, it, vi } from 'vitest';
import { onInit } from './entry.js';
import { manifests } from './manifests.js';

describe('entry point', () => {
  it('registers every package manifest on init', () => {
    const registerMany = vi.fn();

    onInit({} as never, { registerMany } as never);

    expect(registerMany).toHaveBeenCalledWith(manifests);
  });

  it('gives every manifest an alias that starts with DocTypeRules.', () => {
    expect(manifests.every((m) => m.alias.startsWith('DocTypeRules.'))).toBe(true);
  });
});
