// The display rules: the switches on the Rules tab, and the preview button and the links box that the content editor
// no longer shows on a page whose document type hides them.
//
// Something that is not there yet looks the same as something that is hidden. So a check that the button or the box is
// absent always comes after a sign that the rules of the page arrived: the other of the two being visible, or the
// answer to the rules request followed by a moment for the editor to act on it.
import {
  displaySwitch,
  expect,
  infoTab,
  infoView,
  linksBox,
  openDocument,
  openDocumentType,
  openRulesTab,
  previewButton,
  rulesTab,
  saveButton,
  saveWithRules,
  test,
  treeItemLink,
  waitForEffectiveRules,
  type Document,
} from './helpers';
import type { Page } from '@playwright/test';

const HIDDEN = { hidePreview: true, hideLinks: true };
// A property gives the editor a Content tab next to Info; without one it shows no tabs to click.
const WITH_TABS = { properties: ['title'] };

/** Opens the page and waits until its rules arrived and the editor had time to show what they allow. */
async function openWithRules(page: Page, document: Document): Promise<void> {
  const rules = waitForEffectiveRules(page);
  await openDocument(page, document);
  await rules;
  await infoTab(page).click();
  await expect(infoView(page)).toBeVisible();
  await expect(saveButton(page)).toBeVisible();
  await page.waitForTimeout(1000);
}

async function expectShown(page: Page, preview: boolean, links: boolean): Promise<void> {
  // First what is there, so that what is not there is checked after the rules arrived.
  if (preview) {
    await expect(previewButton(page)).toBeVisible();
  }
  if (links) {
    await expect(linksBox(page)).toBeVisible();
  }
  await expect(previewButton(page)).toHaveCount(preview ? 1 : 0);
  await expect(linksBox(page)).toHaveCount(links ? 1 : 0);
}

test('the display switches save with the document type', async ({ page, backend }) => {
  const type = await backend.createDocumentType('display switches', WITH_TABS);
  await openDocumentType(page, type.id);
  await openRulesTab(page);
  await expect(displaySwitch(page, 'preview').locator('input')).not.toBeChecked();
  await expect(displaySwitch(page, 'links').locator('input')).not.toBeChecked();

  await displaySwitch(page, 'preview').click();
  await displaySwitch(page, 'links').click();
  await saveWithRules(page, type.id);

  await page.reload();
  await rulesTab(page).click();
  await expect(displaySwitch(page, 'preview').locator('input')).toBeChecked();
  await expect(displaySwitch(page, 'links').locator('input')).toBeChecked();
  expect((await backend.getRules(type.id)).document).toEqual(HIDDEN);
});

test('a page of a type with both rules has no preview button and no links box, another page has both', async ({
  page,
  backend,
}) => {
  const hiddenType = await backend.createDocumentType('hidden', WITH_TABS);
  const freeType = await backend.createDocumentType('shown', WITH_TABS);
  await backend.putRules(hiddenType.id, { document: HIDDEN });
  const hidden = await backend.createPage('hidden', hiddenType);
  const free = await backend.createPage('shown', freeType);

  await openWithRules(page, hidden);
  await expectShown(page, false, false);

  await openWithRules(page, free);
  await expectShown(page, true, true);
});

test('hide preview alone leaves the links box, and hide links alone leaves the preview button', async ({ page, backend }) => {
  const noPreviewType = await backend.createDocumentType('no preview', WITH_TABS);
  const noLinksType = await backend.createDocumentType('no links', WITH_TABS);
  await backend.putRules(noPreviewType.id, { document: { hidePreview: true } });
  await backend.putRules(noLinksType.id, { document: { hideLinks: true } });
  const noPreview = await backend.createPage('no preview', noPreviewType);
  const noLinks = await backend.createPage('no links', noLinksType);

  await openWithRules(page, noPreview);
  await expectShown(page, false, true);

  await openWithRules(page, noLinks);
  await expectShown(page, true, false);
});

test('going from one page to another in the same editor shows what the rules of each page allow', async ({ page, backend }) => {
  const noPreviewType = await backend.createDocumentType('walk no preview', WITH_TABS);
  const noLinksType = await backend.createDocumentType('walk no links', WITH_TABS);
  await backend.putRules(noPreviewType.id, { document: { hidePreview: true } });
  await backend.putRules(noLinksType.id, { document: { hideLinks: true } });
  const noPreview = await backend.createPage('walk no preview', noPreviewType);
  const noLinks = await backend.createPage('walk no links', noLinksType);

  await openWithRules(page, noPreview);
  await expectShown(page, false, true);

  // Through the tree: Umbraco keeps the editor and its contexts. What is visible on each page tells that its rules
  // arrived, also the second time, when they are not requested again.
  for (const [document, preview, links] of [
    [noLinks, true, false],
    [noPreview, false, true],
    [noLinks, true, false],
  ] as const) {
    await treeItemLink(page, document.name).click();
    await infoTab(page).click();
    await expectShown(page, preview, links);
  }
});

test('a new page of a type with hide preview has no preview button before it is saved', async ({ page, backend }) => {
  const type = await backend.createDocumentType('new page', WITH_TABS);
  await backend.putRules(type.id, { document: { hidePreview: true } });

  const rules = waitForEffectiveRules(page);
  await page.goto(`/umbraco/section/content/workspace/document/create/parent/document-root/null/${type.id}`);
  await rules;
  await infoTab(page).click();

  await expectShown(page, false, true);
});

test('switching the rules off in Settings brings both back', async ({ page, backend }) => {
  const type = await backend.createDocumentType('switch off', WITH_TABS);
  await backend.putRules(type.id, { document: HIDDEN });
  const document = await backend.createPage('switch off', type);
  await openWithRules(page, document);
  await expectShown(page, false, false);

  await openDocumentType(page, type.id);
  await openRulesTab(page);
  await displaySwitch(page, 'preview').click();
  await displaySwitch(page, 'links').click();
  await saveWithRules(page, type.id);

  await openWithRules(page, document);
  await expectShown(page, true, true);
});

test('both are shown when the rules cannot be loaded', async ({ page, backend }) => {
  const type = await backend.createDocumentType('load fails', WITH_TABS);
  await backend.putRules(type.id, { document: HIDDEN });
  const document = await backend.createPage('load fails', type);
  await page.route('**/doctyperules/api/v1/effective**', (route) => route.abort());

  await openDocument(page, document);
  await infoTab(page).click();

  await expectShown(page, true, true);
});
