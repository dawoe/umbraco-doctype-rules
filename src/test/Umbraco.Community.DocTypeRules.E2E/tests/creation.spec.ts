// The creation restrictions: the control on the Rules tab, the types the create dialog of the content tree offers, and
// a move and a duplicate of a restricted page.
//
// A type that is not in the dialog yet looks the same as a type that is refused. So every parent type also allows a
// second type without a restriction, and a check that a type is absent comes after that one is visible.
import {
  creationBoundaries,
  creationMode,
  entityAction,
  expandTreeItem,
  expect,
  openContentRootMenu,
  openDocumentType,
  openRulesTab,
  openTreeMenu,
  rulesTab,
  saveWithRules,
  test,
  treeItemLink,
  type Backend,
  type Document,
  type DocumentType,
} from './helpers';
import type { Locator, Page } from '@playwright/test';

const NO_RESTRICTION = 'Without restriction';
const ONCE_IN_CMS = 'Once in the CMS';
const ONCE_UNDER_PARENT = 'Once under the same parent';
const ONCE_UNDER_ANCESTOR = 'Once under an ancestor';

interface Types {
  /** The type with the restriction. */
  limited: DocumentType;
  /** Allowed next to it, without a restriction. */
  free: DocumentType;
  /** Allows both below it. */
  parent: DocumentType;
}

async function createTypes(backend: Backend): Promise<Types> {
  const limited = await backend.createDocumentType('limited');
  const free = await backend.createDocumentType('unlimited');
  const parent = await backend.createDocumentType('parent', { allowedChildren: [limited.id, free.id] });
  return { limited, free, parent };
}

const openContent = async (page: Page): Promise<void> => {
  await page.goto('/umbraco/section/content');
};

/** Opens the create dialog of a page in the tree, or of the root, checks what it offers and closes it. */
async function expectOffered(page: Page, parent: Document | 'root', types: Types, offered: boolean): Promise<void> {
  const menu = await (parent === 'root' ? openContentRootMenu(page) : openTreeMenu(page, parent.name));
  await entityAction(menu, 'Create').click();
  const dialog = page.locator('umb-document-create-options-modal');
  const option = (type: DocumentType): Locator =>
    dialog.locator('uui-ref-node-document-type').filter({ hasText: type.name });

  await expect(option(types.free)).toBeVisible();
  await expect(option(types.limited)).toHaveCount(offered ? 1 : 0);

  await dialog.getByRole('button', { name: 'Cancel', exact: true }).click();
  await expect(dialog).toHaveCount(0);
}

const boundaryTypes = (page: Page): Locator => creationBoundaries(page).locator('uui-ref-node-document-type');

async function pickBoundary(page: Page, type: DocumentType): Promise<void> {
  await creationBoundaries(page).getByRole('button', { name: 'Choose', exact: true }).click();
  const picker = page.locator('umb-tree-picker-modal');
  await picker.getByRole('button', { name: type.name, exact: true }).click();
  await picker.getByRole('button', { name: 'Choose', exact: true }).click();
  await expect(picker).toHaveCount(0);
  await expect(boundaryTypes(page).filter({ hasText: type.name })).toBeVisible();
}

async function openSavedRules(page: Page): Promise<void> {
  await page.reload();
  await rulesTab(page).click();
}

const selectedMode = (page: Page): Locator => creationMode(page).locator('option:checked');

for (const [label, mode] of [
  [ONCE_IN_CMS, 'onceInCms'],
  [ONCE_UNDER_PARENT, 'onceUnderParent'],
] as const) {
  test(`"${label}" saves with the document type`, async ({ page, backend }) => {
    const type = await backend.createDocumentType('mode');
    await openDocumentType(page, type.id);
    await openRulesTab(page);
    await expect(selectedMode(page)).toHaveText(NO_RESTRICTION);

    await creationMode(page).selectOption({ label });
    await expect(creationBoundaries(page)).toHaveCount(0);
    await saveWithRules(page, type.id);

    await openSavedRules(page);
    await expect(selectedMode(page)).toHaveText(label);
    expect((await backend.getRules(type.id)).document).toEqual({ creation: { mode } });

    await creationMode(page).selectOption({ label: NO_RESTRICTION });
    await saveWithRules(page, type.id);

    await openSavedRules(page);
    await expect(selectedMode(page)).toHaveText(NO_RESTRICTION);
    expect((await backend.getRules(type.id)).document).toEqual({});
  });
}

test('"Once under an ancestor" saves with its boundary types, which can be added and removed', async ({ page, backend }) => {
  const type = await backend.createDocumentType('ancestor mode');
  const first = await backend.createDocumentType('first boundary');
  const second = await backend.createDocumentType('second boundary');
  await openDocumentType(page, type.id);
  await openRulesTab(page);

  await creationMode(page).selectOption({ label: ONCE_UNDER_ANCESTOR });
  await pickBoundary(page, first);
  await saveWithRules(page, type.id);

  await openSavedRules(page);
  await expect(selectedMode(page)).toHaveText(ONCE_UNDER_ANCESTOR);
  await expect(boundaryTypes(page)).toHaveCount(1);
  await expect(boundaryTypes(page).filter({ hasText: first.name })).toBeVisible();
  expect((await backend.getRules(type.id)).document).toEqual({
    creation: { mode: 'onceUnderAncestor', boundaryTypes: [first.id] },
  });

  await pickBoundary(page, second);
  await saveWithRules(page, type.id);

  await openSavedRules(page);
  await expect(boundaryTypes(page)).toHaveCount(2);
  expect((await backend.getRules(type.id)).document).toEqual({
    creation: { mode: 'onceUnderAncestor', boundaryTypes: [first.id, second.id] },
  });

  const firstItem = boundaryTypes(page).filter({ hasText: first.name });
  await firstItem.hover();
  await firstItem.getByRole('button', { name: 'Remove', exact: true }).click();
  await page.locator('umb-confirm-modal').getByRole('button', { name: 'Remove', exact: true }).click();
  await expect(firstItem).toHaveCount(0);
  await saveWithRules(page, type.id);

  await openSavedRules(page);
  await expect(boundaryTypes(page).filter({ hasText: second.name })).toBeVisible();
  await expect(boundaryTypes(page)).toHaveCount(1);
  expect((await backend.getRules(type.id)).document).toEqual({
    creation: { mode: 'onceUnderAncestor', boundaryTypes: [second.id] },
  });
});

test('switching away from "Once under an ancestor" and back shows an empty picker', async ({ page, backend }) => {
  const type = await backend.createDocumentType('mode switch');
  const boundary = await backend.createDocumentType('dropped boundary');
  await openDocumentType(page, type.id);
  await openRulesTab(page);
  await creationMode(page).selectOption({ label: ONCE_UNDER_ANCESTOR });
  await pickBoundary(page, boundary);

  await creationMode(page).selectOption({ label: ONCE_IN_CMS });
  await expect(creationBoundaries(page)).toHaveCount(0);
  await creationMode(page).selectOption({ label: ONCE_UNDER_ANCESTOR });

  await expect(creationBoundaries(page).getByRole('button', { name: 'Choose', exact: true })).toBeVisible();
  await expect(boundaryTypes(page)).toHaveCount(0);

  // Not only empty to the eye: what is picked now is all that is saved.
  const other = await backend.createDocumentType('new boundary');
  await pickBoundary(page, other);
  await saveWithRules(page, type.id);
  expect((await backend.getRules(type.id)).document).toEqual({
    creation: { mode: 'onceUnderAncestor', boundaryTypes: [other.id] },
  });
});

test('a type allowed once in the CMS is not offered anywhere while a page exists', async ({ page, backend }) => {
  const types = await createTypes(backend);
  await backend.putRules(types.limited.id, { document: { creation: { mode: 'onceInCms' } } });
  const parent = await backend.createPage('parent page', types.parent);
  await openContent(page);
  await expectOffered(page, 'root', types, true);
  await expectOffered(page, parent, types, true);

  const only = await backend.createPage('only page', types.limited);
  await expectOffered(page, 'root', types, false);
  await expectOffered(page, parent, types, false);

  await backend.trash(only);
  await expectOffered(page, 'root', types, true);
  await expectOffered(page, parent, types, true);
});

test('a type allowed once under the same parent is offered under a parent without one', async ({ page, backend }) => {
  const types = await createTypes(backend);
  await backend.putRules(types.limited.id, { document: { creation: { mode: 'onceUnderParent' } } });
  const full = await backend.createPage('full parent', types.parent);
  const empty = await backend.createPage('empty parent', types.parent);
  await backend.createPage('only child', types.limited, full);
  await openContent(page);

  await expectOffered(page, full, types, false);
  await expectOffered(page, empty, types, true);
});

test('a type allowed once under an ancestor is offered below another boundary page', async ({ page, backend }) => {
  const types = await createTypes(backend);
  const boundary = await backend.createDocumentType('boundary', {
    allowedChildren: [types.parent.id, types.limited.id, types.free.id],
  });
  await backend.putRules(types.limited.id, {
    document: { creation: { mode: 'onceUnderAncestor', boundaryTypes: [boundary.id] } },
  });
  const fullSite = await backend.createPage('full site', boundary);
  const holder = await backend.createPage('holder', types.parent, fullSite);
  const sibling = await backend.createPage('sibling', types.parent, fullSite);
  await backend.createPage('only below', types.limited, holder);
  const emptySite = await backend.createPage('empty site', boundary);
  const emptyChild = await backend.createPage('empty child', types.parent, emptySite);
  await openContent(page);
  await expandTreeItem(page, fullSite.name);
  await expandTreeItem(page, emptySite.name);

  for (const document of [fullSite, holder, sibling]) {
    await expectOffered(page, document, types, false);
  }
  for (const document of [emptySite, emptyChild]) {
    await expectOffered(page, document, types, true);
  }
});

/** The only page of a type that is allowed once in the CMS, below the first of two parents. */
async function createOnlyPage(backend: Backend) {
  const types = await createTypes(backend);
  await backend.putRules(types.limited.id, { document: { creation: { mode: 'onceInCms' } } });
  const from = await backend.createPage('from', types.parent);
  const to = await backend.createPage('to', types.parent);
  const only = await backend.createPage('only page', types.limited, from);
  return { limited: types.limited, from, to, only };
}

/** Starts an action on a page below another one, in the tree, and picks a page in the dialog that it opens. */
async function pickTarget(
  page: Page,
  action: 'MoveTo' | 'DuplicateTo',
  document: Document,
  parent: Document,
  target: Document,
): Promise<Locator> {
  await openContent(page);
  await expandTreeItem(page, parent.name);
  await entityAction(await openTreeMenu(page, document.name), action).click();
  const dialog = page.locator(action === 'MoveTo' ? 'umb-tree-picker-modal' : 'umb-document-duplicate-to-modal');
  await dialog.getByRole('button', { name: target.name, exact: true }).click();
  return dialog;
}

test('the only page of a type allowed once in the CMS can be moved', async ({ page, backend }) => {
  const { limited, from, to, only } = await createOnlyPage(backend);

  const dialog = await pickTarget(page, 'MoveTo', only, from, to);
  await dialog.getByRole('button', { name: 'Move', exact: true }).click();

  await expect.poll(() => backend.getPagesOfType(limited, to)).toEqual([only.id]);
  expect(await backend.getPagesOfType(limited, from)).toEqual([]);
  await openContent(page);
  await expandTreeItem(page, to.name);
  await expect(treeItemLink(page, only.name)).toBeVisible();
});

test('duplicating the only page of a type allowed once in the CMS is refused', async ({ page, backend }) => {
  const { limited, from, to, only } = await createOnlyPage(backend);

  const dialog = await pickTarget(page, 'DuplicateTo', only, from, to);
  const copied = page.waitForResponse((response) => response.url().endsWith(`/document/${only.id}/copy`));
  await dialog.getByRole('button', { name: 'Copy', exact: true }).click();

  // Umbraco switches its error notification off for a duplicate, so the editor sees no message. The answer tells.
  const response = await copied;
  expect(response.status()).toBe(400);
  expect((await response.json()).title).toBe('Operation not permitted');
  expect(await backend.getPagesOfType(limited, to)).toEqual([]);
  expect(await backend.getPagesOfType(limited, from)).toEqual([only.id]);
});
