// Rules are saved with the document type's own Save button and reach the content editor. Proven with the marker
// extension of the test site; the package itself has no rule control yet.
import {
  deleteProperty,
  discardDialog,
  documentMarker,
  expect,
  nameInput,
  openDocumentType,
  openDocumentTypeDialog,
  openNewDocumentType,
  openRulesTab,
  propertyMarker,
  protectionSwitch,
  recordRulesSaves,
  rulesTab,
  saveButton,
  saveFailedAfterLeavingText,
  saveFailedText,
  saveWithRules,
  setAlias,
  startAddingProperty,
  test,
  uniqueName,
  waitForDocumentTypeSave,
  waitForRulesSave,
} from './helpers';

test('saves the rules of a new document type with its Save button', async ({ page, backend }) => {
  const { name } = uniqueName('create');
  await openNewDocumentType(page);
  await nameInput(page).fill(name);
  await (await openRulesTab(page)).fill('created');

  const created = waitForDocumentTypeSave(page, 'POST');
  const rulesSaved = await saveWithRules(page);

  const id = (await created).request().postDataJSON().id;
  expect(rulesSaved.url()).toContain(id);
  expect((await backend.getRules(id)).document).toEqual({ e2eMarker: 'created' });
});

test('saves changed rules and shows them after a reload', async ({ page, backend }) => {
  const type = await backend.createDocumentType('update');
  await backend.putRules(type.id, { document: { e2eMarker: 'old' } });
  await openDocumentType(page, type.id);
  const marker = await openRulesTab(page);
  await expect(marker).toHaveValue('old');

  await marker.fill('new');
  await saveWithRules(page, type.id);

  expect((await backend.getRules(type.id)).document).toEqual({ e2eMarker: 'new' });
  await page.reload();
  await expect(await openRulesTab(page)).toHaveValue('new');
});

test('saves a change of only the rules with Ctrl+S', async ({ page, backend }) => {
  const type = await backend.createDocumentType('shortcut');
  await openDocumentType(page, type.id);
  await (await openRulesTab(page)).fill('shortcut');

  const documentTypeSaved = waitForDocumentTypeSave(page, 'PUT');
  await saveWithRules(page, type.id, () => page.keyboard.press('Control+s'));

  expect((await documentTypeSaved).status()).toBe(200);
  expect((await backend.getRules(type.id)).document).toEqual({ e2eMarker: 'shortcut' });
});

test('saves the rules of a new property with the document type', async ({ page, backend }) => {
  const type = await backend.createDocumentType('property', { properties: ['first'] });
  const saves = recordRulesSaves(page);
  await openDocumentType(page, type.id);

  const dialog = await startAddingProperty(page, 'Second');
  await dialog.getByRole('tab', { name: 'Rules' }).click();
  await propertyMarker(page).fill('on the property');
  await dialog.getByLabel('Submit').click();
  await expect(dialog).toHaveCount(0);
  // Only the document type's Save stores them.
  expect(saves).toHaveLength(0);

  const documentTypeSaved = waitForDocumentTypeSave(page, 'PUT');
  await saveWithRules(page, type.id);

  const properties: Array<{ id: string; alias: string }> = (await documentTypeSaved).request().postDataJSON().properties;
  const key = properties.find((property) => property.alias === 'second')!.id;
  expect((await backend.getRules(type.id)).properties).toEqual({ [key]: { e2eMarker: 'on the property' } });
});

test('removes the rules of a removed property', async ({ page, backend }) => {
  const type = await backend.createDocumentType('removed', { properties: ['kept', 'removed'] });
  const [kept, removed] = type.properties;
  await backend.putRules(type.id, {
    properties: { [kept]: { e2eMarker: 'kept' }, [removed]: { e2eMarker: 'removed' } },
  });
  await openDocumentType(page, type.id);
  // The rules are loaded before the property goes, as for an editor who has been looking at them.
  await openRulesTab(page);
  await page.getByRole('tab', { name: 'Design', exact: true }).click();

  await deleteProperty(page, 'removed');
  await saveWithRules(page, type.id);

  expect((await backend.getRules(type.id)).properties).toEqual({ [kept]: { e2eMarker: 'kept' } });
});

test('saves no rules when creating the document type is rejected', async ({ page, backend }) => {
  const existing = await backend.createDocumentType('taken');
  const { name, alias } = uniqueName('rejected create');
  const saves = recordRulesSaves(page);
  await openNewDocumentType(page);
  await nameInput(page).fill(name);
  await setAlias(page, existing.alias);
  await (await openRulesTab(page)).fill('rejected');

  const rejected = waitForDocumentTypeSave(page, 'POST');
  await saveButton(page).click();
  const response = await rejected;
  expect(response.status()).toBe(400);
  const id = response.request().postDataJSON().id;
  await expect(page.locator('uui-toast-notification').first()).toBeVisible();

  expect(saves).toHaveLength(0);
  expect((await backend.getRulesResponse(id)).status()).toBe(404);

  // The draft survives the rejection and goes with the save that succeeds.
  await setAlias(page, alias);
  await saveWithRules(page, id);
  expect(saves).toHaveLength(1);
  expect((await backend.getRules(id)).document).toEqual({ e2eMarker: 'rejected' });
});

test('keeps the stored rules when updating the document type is rejected', async ({ page, backend }) => {
  const existing = await backend.createDocumentType('taken');
  const type = await backend.createDocumentType('rejected update');
  await backend.putRules(type.id, { document: { e2eMarker: 'old' } });
  const saves = recordRulesSaves(page);
  await openDocumentType(page, type.id);
  await setAlias(page, existing.alias);
  const marker = await openRulesTab(page);
  await expect(marker).toHaveValue('old');
  await marker.fill('new');

  const rejected = waitForDocumentTypeSave(page, 'PUT');
  await saveButton(page).click();
  expect((await rejected).status()).toBe(400);
  await expect(page.locator('uui-toast-notification').first()).toBeVisible();

  expect(saves).toHaveLength(0);
  expect((await backend.getRules(type.id)).document).toEqual({ e2eMarker: 'old' });

  await setAlias(page, type.alias);
  await saveWithRules(page, type.id);
  expect(saves).toHaveLength(1);
  expect((await backend.getRules(type.id)).document).toEqual({ e2eMarker: 'new' });
});

test('reports a failed rules save and retries it on the next save', async ({ page, backend }) => {
  const type = await backend.createDocumentType('failure');
  const { name } = uniqueName('failure renamed');
  await openDocumentType(page, type.id);
  await nameInput(page).fill(name);
  await (await openRulesTab(page)).fill('second time');
  let failures = 0;
  await page.route(`**/umbraco/doctyperules/api/v1/document-type/${type.id}`, async (route) => {
    if (route.request().method() === 'PUT' && failures === 0) {
      failures++;
      await route.fulfill({ status: 500, contentType: 'application/problem+json', body: '{"status":500}' });
    } else {
      await route.fallback();
    }
  });

  const failed = waitForRulesSave(page, type.id);
  await saveButton(page).click();
  expect((await failed).status()).toBe(500);

  const message = page.getByRole('alert').filter({ hasText: saveFailedText(name) });
  await expect(message).toBeVisible();
  expect((await backend.getDocumentType(type.id)).name).toBe(name);
  expect((await backend.getRules(type.id)).document).toEqual({});

  await saveWithRules(page, type.id);
  expect((await backend.getRules(type.id)).document).toEqual({ e2eMarker: 'second time' });
  // It would not be true any more.
  await expect(message).toHaveCount(0);
});

test('saves the rules from the document type dialog of a document, which closes on save', async ({ page, backend }) => {
  const type = await backend.createDocumentType('dialog', { properties: ['title'] });
  await backend.putRules(type.id, { document: { e2eMarker: 'old' } });
  const document = await backend.createDocument('page', type);
  const dialog = await openDocumentTypeDialog(page, document, type);
  const marker = await openRulesTab(page);
  await expect(marker).toHaveValue('old');
  await marker.fill('from the dialog');

  await saveWithRules(page, type.id, () => dialog.getByRole('button', { name: 'Save', exact: true }).click());

  await expect(dialog).toHaveCount(0);
  await expect(discardDialog(page)).toHaveCount(0);
  expect((await backend.getRules(type.id)).document).toEqual({ e2eMarker: 'from the dialog' });
});

test('keeps telling that the rules were not saved after the document type dialog closed', async ({ page, backend }) => {
  const type = await backend.createDocumentType('dialog failure', { properties: ['title'] });
  const document = await backend.createDocument('page', type);
  const dialog = await openDocumentTypeDialog(page, document, type);
  await (await openRulesTab(page)).fill('lost');
  await page.route(`**/umbraco/doctyperules/api/v1/document-type/${type.id}`, async (route) => {
    if (route.request().method() === 'PUT') {
      await route.fulfill({ status: 500, contentType: 'application/problem+json', body: '{"status":500}' });
    } else {
      await route.fallback();
    }
  });

  const failed = waitForRulesSave(page, type.id);
  await dialog.getByRole('button', { name: 'Save', exact: true }).click();
  expect((await failed).status()).toBe(500);
  await expect(dialog).toHaveCount(0);

  const message = page.locator('uui-toast-notification').filter({ hasText: saveFailedAfterLeavingText(type.name) });
  await expect(message).toBeVisible();
  // Umbraco closes a notification by itself unless this is null.
  await expect(message).toHaveJSProperty('autoClose', null);
  expect((await backend.getRules(type.id)).document).toEqual({});
});

test('asks once before leaving with unsaved rules', async ({ page, backend }) => {
  const type = await backend.createDocumentType('leave');
  const other = await backend.createDocumentType('other');
  await backend.putRules(type.id, { document: { e2eMarker: 'old' } });
  await openDocumentType(page, type.id);
  const marker = await openRulesTab(page);
  await expect(marker).toHaveValue('old');
  await marker.fill('unsaved');
  // The tree shows the siblings of the open document type.
  const otherItem = page.getByRole('link', { name: other.name, exact: true });

  await otherItem.click();
  await expect(discardDialog(page)).toHaveCount(1);
  await discardDialog(page).getByRole('button', { name: 'Stay' }).click();

  await expect(discardDialog(page)).toHaveCount(0);
  await expect(page).toHaveURL(new RegExp(type.id));
  await expect(documentMarker(page)).toHaveValue('unsaved');

  await otherItem.click();
  await expect(discardDialog(page)).toHaveCount(1);
  await discardDialog(page).getByRole('button', { name: 'Discard changes' }).click();

  await expect(page).toHaveURL(new RegExp(other.id));
  await expect(nameInput(page)).toHaveValue(other.name);
  await expect(discardDialog(page)).toHaveCount(0);
  expect((await backend.getRules(type.id)).document).toEqual({ e2eMarker: 'old' });
});

test('shows only the tabs and groups on the Rules tab of an element type', async ({ page }) => {
  const { name } = uniqueName('element');
  await openNewDocumentType(page, 'element');
  await nameInput(page).fill(name);
  const created = waitForDocumentTypeSave(page, 'POST');
  await saveButton(page).click();
  const response = await created;
  expect(response.status()).toBe(201);
  expect(response.request().postDataJSON().isElement).toBe(true);

  // The controls show once the rules of the document type are loaded.
  const id = response.request().postDataJSON().id;
  const rulesLoaded = page.waitForResponse((r) => r.url().includes(`/doctyperules/api/v1/document-type/${id}`));
  await openDocumentType(page, id);
  await rulesLoaded;
  await rulesTab(page).click();

  await expect(page.locator('doc-type-rules-containers-editor')).toContainText(
    'This document type has no tabs or groups of its own.',
  );
  await expect(protectionSwitch(page, 'unpublish')).toHaveCount(0);
  await expect(documentMarker(page)).toHaveCount(0);
});

test('gives the content editor the effective rules, including those of compositions', async ({ page, backend }) => {
  const composition = await backend.createDocumentType('composition', { properties: ['composed'] });
  const [composed] = composition.properties;
  await backend.putRules(composition.id, { properties: { [composed]: { e2eMarker: 'from the composition' } } });
  const type = await backend.createDocumentType('composing', { compositions: [composition.id] });
  const document = await backend.createDocument('page', type);

  await page.goto(`/umbraco/section/content/workspace/document/edit/${document}`);

  const effective = page.getByTestId('dtr-e2e-effective');
  await expect.poll(async () => JSON.parse((await effective.textContent()) || 'null')).toMatchObject({
    documentTypeKey: type.id,
    properties: { [composed]: { e2eMarker: 'from the composition' } },
  });
});
