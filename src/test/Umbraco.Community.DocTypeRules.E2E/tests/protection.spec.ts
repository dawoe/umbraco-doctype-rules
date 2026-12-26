// The protection rules: the switches on the Rules tab, the actions Umbraco no longer offers on a protected page, and
// what the server refuses where an action is still there.
import {
  cannotDeleteText,
  closeMenu,
  documentTypeOwnRuleText,
  entityAction,
  expect,
  notification,
  openDocument,
  openDocumentType,
  openPublishMenu,
  openRulesTab,
  openTreeMenu,
  openWorkspaceMenu,
  pagesBelowDeleteText,
  protectionSwitch,
  REFUSAL_HEADLINE,
  rulesTab,
  saveWithRules,
  test,
  treeItemLink,
  type Backend,
  type Document,
  type DocumentType,
} from './helpers';
import type { Locator, Page } from '@playwright/test';

const PROTECTED = { preventUnpublish: true, preventDelete: true };

async function publishedPage(backend: Backend, type: DocumentType, purpose: string, parent?: Document): Promise<Document> {
  const document = await backend.createPage(purpose, type, parent);
  await backend.publish(document);
  return document;
}

async function confirmTrash(page: Page): Promise<void> {
  await page.locator('uui-modal-container').getByRole('button', { name: 'Trash', exact: true }).click();
}

/** Both menus of the open page, with the tree menu: what is always offered is waited for, so the menu is there. */
async function expectPageActions(page: Page, document: Document, offered: boolean): Promise<void> {
  const count = offered ? 1 : 0;
  await openDocument(page, document);

  for (const open of [() => openTreeMenu(page, document.name), () => openWorkspaceMenu(page)]) {
    const menu = await open();
    await expect(entityAction(menu, 'Publish')).toBeVisible();
    await expect(entityAction(menu, 'Unpublish')).toHaveCount(count);
    await expect(entityAction(menu, 'RecycleBin.Trash')).toHaveCount(count);
    await closeMenu(page);
  }

  const items: Locator = await openPublishMenu(page);
  await expect(items.filter({ hasText: 'Schedule' })).toBeVisible();
  await expect(items.filter({ hasText: 'Unpublish' })).toHaveCount(count);
}

test('the switches save with the document type', async ({ page, backend }) => {
  const type = await backend.createDocumentType('switches');
  await openDocumentType(page, type.id);
  await openRulesTab(page);
  await expect(protectionSwitch(page, 'unpublish').locator('input')).not.toBeChecked();
  await expect(protectionSwitch(page, 'delete').locator('input')).not.toBeChecked();

  await protectionSwitch(page, 'unpublish').click();
  await protectionSwitch(page, 'delete').click();
  await saveWithRules(page, type.id);

  await page.reload();
  await rulesTab(page).click();
  await expect(protectionSwitch(page, 'unpublish').locator('input')).toBeChecked();
  await expect(protectionSwitch(page, 'delete').locator('input')).toBeChecked();
  expect((await backend.getRules(type.id)).document).toEqual(PROTECTED);
});

test('a protected page does not offer unpublish, trash and delete', async ({ page, backend }) => {
  const protectedType = await backend.createDocumentType('protected');
  const freeType = await backend.createDocumentType('free');
  const trashedProtected = await backend.createPage('trashed protected', protectedType);
  const trashedFree = await backend.createPage('trashed free', freeType);
  // Trashed before the rule is set: it cannot be afterwards.
  await backend.trash(trashedProtected);
  await backend.trash(trashedFree);
  await backend.putRules(protectedType.id, { document: PROTECTED });
  const protectedPage = await publishedPage(backend, protectedType, 'protected page');
  const freePage = await publishedPage(backend, freeType, 'free page');

  await expectPageActions(page, protectedPage, false);
  await expectPageActions(page, freePage, true);

  for (const [document, count] of [
    [trashedProtected, 0],
    [trashedFree, 1],
  ] as const) {
    await openDocument(page, document);
    const menu = await openWorkspaceMenu(page);
    // "Restore" is offered on every trashed page.
    await expect(menu.getByTestId('entity-action:Umb.EntityAction.Document.RecycleBin.Restore')).toBeVisible();
    await expect(entityAction(menu, 'Delete')).toHaveCount(count);
  }

  await page.goto('/umbraco/section/content');
  await page.getByRole('button', { name: /expand child items for Recycle Bin/i }).click();
  for (const [document, count] of [
    [trashedProtected, 0],
    [trashedFree, 1],
  ] as const) {
    const menu = await openTreeMenu(page, document.name);
    await expect(menu.getByTestId('entity-action:Umb.EntityAction.Document.RecycleBin.Restore')).toBeVisible();
    await expect(entityAction(menu, 'Delete')).toHaveCount(count);
    await closeMenu(page);
  }
});

test("trashing the parent of a protected page is refused with the package's message", async ({ page, backend }) => {
  const childType = await backend.createDocumentType('child');
  const parentType = await backend.createDocumentType('parent', { allowedChildren: [childType.id] });
  const parent = await backend.createPage('parent page', parentType);
  await backend.createPage('child page', childType, parent);
  await backend.putRules(childType.id, { document: { preventDelete: true } });
  await page.goto('/umbraco/section/content');

  const menu = await openTreeMenu(page, parent.name);
  await entityAction(menu, 'RecycleBin.Trash').click();
  await confirmTrash(page);

  const refusal = notification(page, pagesBelowDeleteText(parent.name, 1));
  await expect(refusal).toBeVisible();
  await expect(refusal).toContainText(REFUSAL_HEADLINE);
  await page.reload();
  await expect(treeItemLink(page, parent.name)).toBeVisible();
  expect((await backend.getDocument(parent)).isTrashed).toBe(false);
});

test('a bulk trash skips the protected page', async ({ page, backend }) => {
  const protectedType = await backend.createDocumentType('protected child');
  const freeType = await backend.createDocumentType('free child');
  const parentType = await backend.createDocumentType('collection', {
    allowedChildren: [protectedType.id, freeType.id],
    collection: true,
  });
  const parent = await backend.createPage('collection page', parentType);
  const protectedPage = await backend.createPage('kept page', protectedType, parent);
  const freePage = await backend.createPage('removed page', freeType, parent);
  await backend.putRules(protectedType.id, { document: { preventDelete: true } });
  await openDocument(page, parent);

  const card = (document: Document): Locator =>
    page.locator('umb-entity-collection-item-card').filter({ hasText: document.name });
  const row = (document: Document): Locator => page.locator('uui-table-row').filter({ hasText: document.name });
  const expectTrashOffered = async (item: Locator, offered: boolean): Promise<void> => {
    await item.hover();
    await item.getByRole('button', { name: /^View actions/ }).click();
    const menu = page.locator('umb-entity-action-list').filter({ visible: true }).last();
    await expect(entityAction(menu, 'Publish')).toBeVisible();
    await expect(entityAction(menu, 'RecycleBin.Trash')).toHaveCount(offered ? 1 : 0);
    await closeMenu(page);
  };

  // The menus of the collection do not offer Trash on the protected page either.
  await expectTrashOffered(card(protectedPage), false);
  await expectTrashOffered(card(freePage), true);
  await page.getByRole('button', { name: 'Switch view' }).click();
  await page.getByRole('button', { name: 'List', exact: true }).click();
  await expectTrashOffered(row(protectedPage), false);
  await expectTrashOffered(row(freePage), true);

  for (const document of [protectedPage, freePage]) {
    // The checkbox of a row takes the place of its icon.
    await row(document).locator('uui-table-cell').first().click();
  }
  await page.locator('umb-collection-selection-actions').getByRole('button', { name: 'Trash', exact: true }).click();
  await confirmTrash(page);

  await expect(notification(page, cannotDeleteText(protectedPage.name, protectedType.name))).toContainText(
    REFUSAL_HEADLINE,
  );
  await expect.poll(async () => (await backend.getDocument(freePage)).isTrashed).toBe(true);
  expect((await backend.getDocument(protectedPage)).isTrashed).toBe(false);
  await page.reload();
  await expect(card(protectedPage)).toBeVisible();
  await expect(card(freePage)).toHaveCount(0);
});

test('switching the rule off brings the actions back without a reload', async ({ page, backend }) => {
  const type = await backend.createDocumentType('switch off');
  await backend.putRules(type.id, { document: PROTECTED });
  const document = await publishedPage(backend, type, 'released page');
  await page.goto('/umbraco/section/content');
  const before = await openTreeMenu(page, document.name);
  await expect(entityAction(before, 'Publish')).toBeVisible();
  await expect(entityAction(before, 'Unpublish')).toHaveCount(0);
  await closeMenu(page);
  // Gone after a reload of the page.
  await page.evaluate(() => Object.assign(window, { dtrSamePage: true }));

  // To the document type through Umbraco's own router.
  await page.evaluate((url) => window.history.pushState(null, '', url), `/umbraco/section/settings/workspace/document-type/edit/${type.id}`);
  await rulesTab(page).click();
  await protectionSwitch(page, 'unpublish').click();
  await saveWithRules(page, type.id);
  await page.getByRole('tab', { name: 'Content', exact: true }).first().click();

  const after = await openTreeMenu(page, document.name);
  await expect(entityAction(after, 'Publish')).toBeVisible();
  // A new menu offers every action until the rules are loaded. Trash, hidden by the rule that stays on, shows they are.
  await expect(entityAction(after, 'RecycleBin.Trash')).toHaveCount(0);
  await expect(entityAction(after, 'Unpublish')).toBeVisible();
  expect(await page.evaluate(() => 'dtrSamePage' in window)).toBe(true);
});

test('the server refuses a direct delete', async ({ backend }) => {
  const type = await backend.createDocumentType('direct delete');
  const document = await backend.createPage('undeletable page', type);
  await backend.putRules(type.id, { document: { preventDelete: true } });

  const response = await backend.deleteDocument(document);

  expect(response.status()).toBe(400);
  const notifications: Array<{ category: string; message: string }> = JSON.parse(
    response.headers()['umb-notifications'] ?? '[]',
  );
  expect(notifications).toContainEqual(
    expect.objectContaining({ category: REFUSAL_HEADLINE, message: cannotDeleteText(document.name, type.name) }),
  );
  expect((await backend.getDocument(document)).isTrashed).toBe(false);
});

// Umbraco 17.0.0 answers success for a deletion that was cancelled, so what counts is what is left afterwards.
test('refuses to delete a document type that has protected pages', async ({ page, backend }) => {
  const type = await backend.createDocumentType('undeletable type');
  await backend.createPage('page of undeletable type', type);
  await backend.putRules(type.id, { document: { preventDelete: true } });
  const expandDocumentTypes = () =>
    page.getByRole('button', { name: /expand child items for Document Types/i }).click();
  await page.goto('/umbraco/section/settings');
  await expandDocumentTypes();

  const menu = await openTreeMenu(page, type.name);
  await menu.getByTestId('entity-action:Umb.EntityAction.DocumentType.Delete').click();
  await page.locator('umb-confirm-modal').getByRole('button', { name: 'Delete', exact: true }).click();

  await expect(notification(page, documentTypeOwnRuleText(type.name, type.name, 1))).toContainText(REFUSAL_HEADLINE);
  // No success message next to it, and the type stays in the tree.
  await expect(page.locator('uui-toast-notification')).toHaveCount(1);
  await expect(treeItemLink(page, type.name)).toBeVisible();

  await page.reload();
  await expandDocumentTypes();
  await expect(treeItemLink(page, type.name)).toBeVisible();
  expect((await backend.getDocumentType(type.id)).name).toBe(type.name);
});
