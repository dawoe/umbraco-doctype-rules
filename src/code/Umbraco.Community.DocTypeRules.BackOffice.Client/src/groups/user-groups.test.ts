import { describe, expect, it, vi } from 'vitest';
import { UserGroupsSource } from './user-groups.js';

const groups = [{ alias: 'editor', name: 'Editors' }];

describe('UserGroupsSource', () => {
  it('sends one request for two callers', async () => {
    const load = vi.fn().mockResolvedValue(groups);
    const source = new UserGroupsSource(load);

    const [first, second] = await Promise.all([source.get(), source.get()]);

    expect(load).toHaveBeenCalledTimes(1);
    expect(first).toEqual(groups);
    expect(second).toEqual(groups);
    expect(await source.get()).toEqual(groups);
    expect(load).toHaveBeenCalledTimes(1);
  });

  it('sends a new request after a failure', async () => {
    const load = vi.fn().mockResolvedValueOnce(undefined).mockResolvedValue(groups);
    const source = new UserGroupsSource(load);

    expect(await source.get()).toBeUndefined();
    expect(await source.get()).toEqual(groups);
    expect(load).toHaveBeenCalledTimes(2);
  });
});
