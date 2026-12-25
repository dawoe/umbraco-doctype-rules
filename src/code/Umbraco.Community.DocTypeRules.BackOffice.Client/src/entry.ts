import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';
import type { UmbEntryPointOnInit } from '@umbraco-cms/backoffice/extension-api';
import { client } from './api/client.gen.js';
import { markClientConfigured } from './client-ready.js';
import { manifests } from './manifests.js';

export const onInit: UmbEntryPointOnInit = (host, extensionRegistry) => {
  extensionRegistry.registerMany(manifests);

  // Configure the generated Management API client from Umbraco's auth context: server URL, credentials and bearer
  // token (with refresh). No base URL is baked into the bundle. Umbraco 17.0 has no `configureClient`.
  host.consumeContext(UMB_AUTH_CONTEXT, (authContext) => {
    if (!authContext) {
      return;
    }

    const { base, credentials, token } = authContext.getOpenApiConfiguration();
    client.setConfig({ baseUrl: base, credentials, auth: token });
    markClientConfigured();
  });
};
