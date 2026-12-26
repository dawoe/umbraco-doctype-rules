// `test` from the helpers keeps the login usable for the tests that follow.
import { test, expect } from './helpers';

// Smoke tests for the installed package (single-site profile, logged in through auth.setup.ts).

test('serves the client bundle', async ({ request }) => {
  const response = await request.get('/App_Plugins/DocTypeRules/entry-point.js');

  expect(response.status()).toBe(200);
});

test('loads the package in the backoffice', async ({ page }) => {
  await page.goto('/umbraco/section/settings');
  await page.getByRole('link', { name: 'Extension Insights' }).click();

  await expect(page.getByText('DocTypeRules Entry Point')).toBeVisible();
});
