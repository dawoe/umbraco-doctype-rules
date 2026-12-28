import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { describe, expect, it, vi } from 'vitest';
import { UserGroupsSource } from './user-groups.js';

const groups = [{ alias: 'editor', name: 'Editors' }];
const host = {} as UmbControllerHost;

describe('UserGroupsSource', () => {
  it('sends one request for two callers', async () => {
    const load = vi.fn().mockResolvedValue(groups);
    const source = new UserGroupsSource(load);

    const [first, second] = await Promise.all([source.get(host), source.get(host)]);

    expect(load).toHaveBeenCalledTimes(1);
    expect(first).toEqual(groups);
    expect(second).toEqual(groups);
    expect(await source.get(host)).toEqual(groups);
    expect(load).toHaveBeenCalledTimes(1);
  });

  it('sends a new request after a failure', async () => {
    const load = vi.fn().mockResolvedValueOnce(undefined).mockResolvedValue(groups);
    const source = new UserGroupsSource(load);

    expect(await source.get(host)).toBeUndefined();
    expect(await source.get(host)).toEqual(groups);
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('answers undefined and sends a new request after a rejection', async () => {
    const load = vi.fn().mockRejectedValueOnce(new Error('no chunk')).mockResolvedValue(groups);
    const source = new UserGroupsSource(load);

    expect(await Promise.all([source.get(host), source.get(host)])).toEqual([undefined, undefined]);
    expect(load).toHaveBeenCalledTimes(1);
    expect(await source.get(host)).toEqual(groups);
    expect(load).toHaveBeenCalledTimes(2);
  });

  it('makes a request with the host of the caller that needs it', async () => {
    const load = vi.fn().mockResolvedValueOnce(undefined).mockResolvedValue(groups);
    const source = new UserGroupsSource(load);
    const later = {} as UmbControllerHost;

    await source.get(host);
    await source.get(later);

    expect(load.mock.calls[0][0]).toBe(host);
    expect(load.mock.calls[1][0]).toBe(later);
  });
});
