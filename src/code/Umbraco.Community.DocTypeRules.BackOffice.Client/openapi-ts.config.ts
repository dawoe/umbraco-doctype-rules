import { defineConfig } from '@hey-api/openapi-ts';

// Generates the typed client for the package's Management API into src/api (committed).
// Run `npm run generate-client` while the test site runs on the single-site profile, or point
// OPENAPI_URL at another running site. For the local self-signed dev certificate set
// NODE_TLS_REJECT_UNAUTHORIZED=0 in the shell (local development only, never anywhere real).
// The base URL is NOT baked into the client: the requests go through Umbraco's own HTTP client,
// see src/rules/rules.requests.ts.
const input = process.env.OPENAPI_URL ?? 'https://localhost:44401/umbraco/swagger/doctype-rules/swagger.json';

// The document has no `servers`, so the generator would infer the origin it was fetched from (a dev-machine URL) into
// the generated types. The generator has no hook to change the document, so it is fetched here and gets a relative
// server.
async function loadDocument(): Promise<Record<string, unknown>> {
  const response = await fetch(input);

  if (!response.ok) {
    throw new Error(`Could not load ${input}: ${response.status}`);
  }

  return { ...(await response.json()), servers: [{ url: '/' }] };
}

export default defineConfig(async () => ({
  input: await loadDocument(),
  output: {
    path: 'src/api',
  },
  plugins: [
    {
      name: '@hey-api/client-fetch',
      // No baseUrl from the OpenAPI document: the server URL comes from Umbraco's HTTP client at runtime.
      // Errors reject, so Umbraco's tryExecute can map them and show the problem details.
      baseUrl: false,
      throwOnError: true,
    },
    '@hey-api/typescript',
    '@hey-api/sdk',
  ],
}));
