// Does a property inside a block follow Umbraco's property view guard every time a rule is switched on and off?
// The rules that hide a property in a block depend on it. The probe `block-guard-probe.js` of the test site puts the
// rule on the guard and writes back what the guard holds, so a failure tells the guard from the property list.
import { blockListValue, expect, openDocument, test, type Backend } from './helpers';
import type { Locator, Page } from '@playwright/test';

const ROUNDS = 5;

/** Opens a page with one block whose element type has `title` and `teaser`, and `extra` from a composition. */
async function openPageWithBlock(page: Page, backend: Backend, inline: boolean): Promise<void> {
  const composition = await backend.createDocumentType('block extra', { properties: ['extra'], isElement: true });
  const block = await backend.createDocumentType('block', {
    properties: ['title', 'teaser'],
    compositions: [composition.id],
    isElement: true,
  });
  const dataType = await backend.createBlockListDataType('blocks', block.id, { inline });
  const type = await backend.createDocumentType('block page', { properties: [{ alias: 'blocks', dataType }] });
  const document = await backend.createPage('block page', type, undefined, [
    { alias: 'blocks', value: blockListValue([{ contentType: block.id, values: [{ alias: 'title', value: 'One' }] }]) },
  ]);

  await openDocument(page, document);
}

const property = (block: Locator, label: string): Locator =>
  block.locator('umb-block-workspace-view-edit-property').filter({ hasText: label });

async function switchRule(page: Page, denied: boolean): Promise<void> {
  await page.evaluate(
    (detail) => document.dispatchEvent(new CustomEvent('dtr-e2e-block-guard', { detail })),
    { alias: 'title', denied },
  );
  await expect(page.getByTestId('dtr-e2e-block-guard')).toHaveText(denied ? 'denied' : 'permitted');
}

async function expectTitleFollowsTheGuard(page: Page, block: Locator): Promise<void> {
  for (const label of ['title', 'teaser', 'extra']) {
    await expect(property(block, label)).toBeVisible();
  }
  // The composition arrives on its own: let the structure settle.
  await page.waitForTimeout(2000);

  for (let round = 1; round <= ROUNDS; round++) {
    await switchRule(page, true);
    await expect.soft(property(block, 'title'), `round ${round}: title is hidden when denied`).toHaveCount(0);
    await expect.soft(property(block, 'teaser'), `round ${round}: teaser stays when title is denied`).toBeVisible();

    await switchRule(page, false);
    await expect.soft(property(block, 'title'), `round ${round}: title is back once when permitted`).toHaveCount(1);
  }
}

test('a property in a block dialog follows a guard rule every time', async ({ page, backend }) => {
  // A property that does not follow costs the full wait in every round.
  test.slow();
  await openPageWithBlock(page, backend, false);
  await page.locator('umb-block-list-entry umb-ref-list-block').click();

  await expectTitleFollowsTheGuard(page, page.locator('umb-workspace-modal'));
});

test('a property in an inline block follows a guard rule every time', async ({ page, backend }) => {
  test.slow();
  await openPageWithBlock(page, backend, true);
  const block = page.locator('umb-inline-list-block');
  await block.locator('button#open-part').click();

  await expectTitleFollowsTheGuard(page, block);
});
