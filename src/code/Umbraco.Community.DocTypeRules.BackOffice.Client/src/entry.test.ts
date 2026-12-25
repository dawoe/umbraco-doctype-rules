import { describe, expect, it, vi } from 'vitest';
import { client } from './api/client.gen.js';
import { whenClientConfigured } from './client-ready.js';
import { onInit } from './entry.js';
import en from './localization/en.js';
import { manifests } from './manifests.js';

vi.mock('@umbraco-cms/backoffice/auth', () => ({ UMB_AUTH_CONTEXT: 'UmbAuthContext' }));

const hostWith = (authContext: unknown) => ({
  consumeContext: vi.fn((_token: unknown, callback: (context: unknown) => void) => callback(authContext)),
});

describe('entry point', () => {
  it('registers every package manifest on init', () => {
    const registerMany = vi.fn();

    onInit(hostWith(undefined) as never, { registerMany } as never);

    expect(registerMany).toHaveBeenCalledWith(manifests);
  });

  it('leaves the API client alone without an auth context', () => {
    const setConfig = vi.spyOn(client, 'setConfig');

    onInit(hostWith(undefined) as never, { registerMany: vi.fn() } as never);

    expect(setConfig).not.toHaveBeenCalled();
    setConfig.mockRestore();
  });

  it('configures the API client from the auth context', async () => {
    const token = vi.fn();
    const host = hostWith({
      getOpenApiConfiguration: () => ({ base: 'https://site.example', credentials: 'include', token }),
    });

    onInit(host as never, { registerMany: vi.fn() } as never);

    expect(host.consumeContext).toHaveBeenCalledWith('UmbAuthContext', expect.any(Function));
    expect(client.getConfig()).toMatchObject({ baseUrl: 'https://site.example', credentials: 'include', auth: token });
    await expect(whenClientConfigured).resolves.toBeUndefined();
  });

  it('gives every manifest an alias that starts with DocTypeRules.', () => {
    expect(manifests.every((m) => m.alias.startsWith('DocTypeRules.'))).toBe(true);
  });

  it('registers the English texts', () => {
    expect(manifests).toContainEqual(expect.objectContaining({ type: 'localization', meta: { culture: 'en' } }));
    expect(Object.keys(en.docTypeRules)).toEqual(['rulesTab', 'propertyRulesTab', 'noRules', 'saveFailed', 'saveInvalid']);
  });
});
