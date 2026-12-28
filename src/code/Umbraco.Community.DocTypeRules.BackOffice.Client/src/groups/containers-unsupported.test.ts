import { describe, expect, it, vi } from 'vitest';
import { notifyContainersUnsupportedOnce } from './containers-unsupported.js';

const fakeStorage = () => {
  const values = new Map<string, string>();

  return {
    getItem: (key: string) => values.get(key) ?? null,
    setItem: (key: string, value: string) => void values.set(key, value),
  };
};

const fail = (): never => {
  throw new Error('no storage');
};

describe('containers unsupported', () => {
  it('notifies once per storage', () => {
    const notify = vi.fn();
    const storage = fakeStorage();

    notifyContainersUnsupportedOnce(notify, storage);
    notifyContainersUnsupportedOnce(notify, storage);
    expect(notify).toHaveBeenCalledTimes(1);
    expect(storage.getItem('DocTypeRules.containersUnsupported')).not.toBeNull();

    notifyContainersUnsupportedOnce(notify, fakeStorage());
    expect(notify).toHaveBeenCalledTimes(2);
  });

  it.each([
    ['cannot be read', { getItem: fail, setItem: () => {} }],
    ['cannot be written', { getItem: () => null, setItem: fail }],
  ])('still notifies when the storage %s', (_, storage) => {
    const notify = vi.fn();

    notifyContainersUnsupportedOnce(notify, storage);

    expect(notify).toHaveBeenCalledTimes(1);
  });
});
