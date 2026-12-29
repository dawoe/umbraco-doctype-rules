// "Show only when" in a real backoffice: properties that come and go with the value of another property, on pages and in
// blocks, and the box in the property settings that makes the rule.
//
// Something that is not there yet looks the same as something that is hidden, so every check of an absence comes after
// another property of the same page or block is visible. `recordProperties` tells whether it was there before that.
import {
  blockListValue,
  contentProperty,
  deleteProperty,
  displaySwitch,
  expect,
  nameInput,
  notification,
  openDocument,
  openDocumentType,
  openPropertySettings,
  recordedProperties,
  recordProperties,
  recordRulesSaves,
  rulesTab,
  saveButton,
  saveWithRules,
  showWhenBox,
  showWhenIncomplete,
  showWhenInput,
  showWhenRemove,
  showWhenSelect,
  showWhenStale,
  startAddingProperty,
  test,
  validationMessages,
  waitForDocumentTypeSave,
  waitForRulesSave,
  type Backend,
  type Document,
  type DocumentType,
} from './helpers';
import type { Locator, Page } from '@playwright/test';

const ON = { comparison: 'equals', value: 'true' } as const;
/** Time for Umbraco to go over the properties once more, for a check that nothing comes back. */
const SETTLE_MS = 1000;

async function expectProperties(root: Page | Locator, visible: string[], hidden: string[] = []): Promise<void> {
  for (const alias of visible) {
    await expect(contentProperty(root, alias), `${alias} is there`).toBeVisible();
    await expect(contentProperty(root, alias), `${alias} is there once`).toHaveCount(1);
  }
  for (const alias of hidden) {
    await expect(contentProperty(root, alias), `${alias} is hidden`).toHaveCount(0);
  }
}

const input = (root: Page | Locator, alias: string): Locator => contentProperty(root, alias).locator('input');
const toggle = (root: Page | Locator, alias = 'toggle'): Locator => contentProperty(root, alias).locator('uui-toggle');

/** The property was not on the page for a moment either; the recorder did see the one that is shown. */
async function expectNeverThere(page: Page, alias: string, shown: string): Promise<void> {
  await page.waitForTimeout(SETTLE_MS);
  const recorded = await recordedProperties(page);
  expect(recorded[shown]?.attached, 'the recorder works').toBeGreaterThan(0);
  expect(recorded[alias], `${alias} was never there`).toBeUndefined();
}

test.describe('on a page', () => {
  test('a link picker is there only while a toggle is on', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when toggle', {
      properties: [
        { alias: 'toggle', dataType: await backend.findDataType('True/false') },
        { alias: 'dependent', dataType: await backend.findDataType('Multi URL Picker') },
        'last',
      ],
    });
    const [trigger, dependent] = type.properties;
    await backend.putShowWhen(type.id, { [dependent]: { trigger, ...ON } });
    const document = await backend.createPage('when toggle', type);
    await recordProperties(page);

    await openDocument(page, document);
    await expectProperties(page, ['toggle', 'last'], ['dependent']);
    await expectNeverThere(page, 'dependent', 'toggle');

    await toggle(page).click();
    await expectProperties(page, ['toggle', 'dependent', 'last']);
    await expect(contentProperty(page, 'dependent').locator('umb-input-multi-url')).toBeVisible();

    await toggle(page).click();
    await expectProperties(page, ['toggle', 'last'], ['dependent']);
  });

  test('a property follows the text of a textbox, whatever its case and the spaces around it', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when text', { properties: ['trigger', 'dependent', 'last'] });
    const [trigger, dependent] = type.properties;
    await backend.putShowWhen(type.id, { [dependent]: { trigger, comparison: 'equals', value: 'abc' } });
    const document = await backend.createPage('when text', type);
    await openDocument(page, document);
    await expectProperties(page, ['trigger', 'last'], ['dependent']);

    for (const text of ['abc', ' ABC ']) {
      await input(page, 'trigger').fill(text);
      await expectProperties(page, ['trigger', 'dependent', 'last']);

      await input(page, 'trigger').fill('abd');
      await expectProperties(page, ['trigger', 'last'], ['dependent']);
    }
  });

  test('properties follow the choice in a dropdown', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when dropdown', {
      properties: [
        { alias: 'colour', dataType: await backend.createDropdownDataType('when colours', ['Red', 'Green']) },
        'forRed',
        'forGreen',
        'last',
      ],
    });
    const [trigger, forRed, forGreen] = type.properties;
    await backend.putShowWhen(type.id, {
      [forRed]: { trigger, comparison: 'contains', value: 'Red' },
      [forGreen]: { trigger, comparison: 'contains', value: 'Green' },
    });
    const document = await backend.createPage('when dropdown', type);
    await openDocument(page, document);
    await expectProperties(page, ['colour', 'last'], ['forRed', 'forGreen']);
    const colour = contentProperty(page, 'colour').locator('select');

    await colour.selectOption('Red');
    await expectProperties(page, ['colour', 'forRed', 'last'], ['forGreen']);

    await colour.selectOption('Green');
    await expectProperties(page, ['colour', 'forGreen', 'last'], ['forRed']);
  });

  test('a property follows a number', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when number', {
      properties: [{ alias: 'amount', dataType: await backend.findDataType('Numeric') }, 'dependent', 'last'],
    });
    const [trigger, dependent] = type.properties;
    await backend.putShowWhen(type.id, { [dependent]: { trigger, comparison: 'equals', value: '5' } });
    const document = await backend.createPage('when number', type);
    await openDocument(page, document);
    await expectProperties(page, ['amount', 'last'], ['dependent']);

    // Umbraco's number editor takes the number when the field is left.
    await input(page, 'amount').fill('5');
    await input(page, 'amount').blur();
    await expectProperties(page, ['amount', 'dependent', 'last']);

    await input(page, 'amount').fill('6');
    await input(page, 'amount').blur();
    await expectProperties(page, ['amount', 'last'], ['dependent']);
  });

  test('a property keeps its value while it is hidden, also when the page is saved', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when kept', {
      properties: [{ alias: 'toggle', dataType: await backend.findDataType('True/false') }, 'dependent', 'last'],
    });
    const [trigger, dependent] = type.properties;
    await backend.putShowWhen(type.id, { [dependent]: { trigger, ...ON } });
    const document = await backend.createPage('when kept', type, undefined, [{ alias: 'toggle', value: true }]);
    await openDocument(page, document);
    await expectProperties(page, ['toggle', 'dependent', 'last']);
    await input(page, 'dependent').fill('kept');
    await toggle(page).click();
    await expectProperties(page, ['toggle', 'last'], ['dependent']);

    await savePage(page, document);
    await page.reload();

    await expect(nameInput(page)).toHaveValue(document.name);
    await expectProperties(page, ['toggle', 'last'], ['dependent']);
    await toggle(page).click();
    await expect(input(page, 'dependent')).toHaveValue('kept');
  });

  test('in a split view of two languages each side follows its own toggle', async ({ page, backend }) => {
    test.slow();
    const { first, second } = await backend.createSecondLanguage();
    const type = await backend.createDocumentType('when languages', {
      properties: [
        { alias: 'toggle', dataType: await backend.findDataType('True/false'), variesByCulture: true },
        { alias: 'dependent', variesByCulture: true },
        { alias: 'last', variesByCulture: true },
      ],
      variesByCulture: true,
    });
    const [trigger, dependent] = type.properties;
    await backend.putShowWhen(type.id, { [dependent]: { trigger, ...ON } });
    const document = await backend.createPage(
      'when languages',
      type,
      undefined,
      [
        { alias: 'toggle', value: true, culture: first.isoCode },
        { alias: 'toggle', value: false, culture: second.isoCode },
        { alias: 'last', value: 'Last first', culture: first.isoCode },
        { alias: 'last', value: 'Last second', culture: second.isoCode },
      ],
      [first.isoCode, second.isoCode],
    );
    await openDocument(page, document);
    await expectProperties(page, ['toggle', 'dependent', 'last']);

    await page.locator('umb-document-workspace-split-view-variant-selector').locator('#toggle').click();
    const variant = page.locator('.culture-variant').filter({ hasText: second.name });
    await variant.hover();
    await variant.locator('.split-view').click();

    const sides = page.locator('umb-workspace-split-view');
    await expect(sides).toHaveCount(2);
    const [left, right] = [sides.nth(0), sides.nth(1)];
    await expect(input(left, 'last')).toHaveValue('Last first');
    await expect(input(right, 'last')).toHaveValue('Last second');
    await expectProperties(left, ['toggle', 'dependent', 'last']);
    await expectProperties(right, ['toggle', 'last'], ['dependent']);

    await toggle(right).click();
    await expectProperties(right, ['toggle', 'dependent', 'last']);
    await expectProperties(left, ['toggle', 'dependent', 'last']);

    await toggle(left).click();
    await expectProperties(left, ['toggle', 'last'], ['dependent']);
    await expectProperties(right, ['toggle', 'dependent', 'last']);
  });

  async function savePage(page: Page, document: Document): Promise<void> {
    const saved = page.waitForResponse(
      (response) => response.request().method() === 'PUT' && response.url().endsWith(`/document/${document.id}`),
    );
    await saveButton(page).click();
    expect((await saved).status()).toBe(200);
  }
});

test.describe('in a block', () => {
  for (const inline of [true, false]) {
    test(`a textbox is there only while a toggle is on, ${inline ? 'inline in a block list' : 'in the dialog'}`, async ({
      page,
      backend,
    }) => {
      // The block, its page and their types are created and removed.
      test.slow();
      const type = await backend.createDocumentType('when block', {
        properties: [{ alias: 'toggle', dataType: await backend.findDataType('True/false') }, 'dependent', 'last'],
        isElement: true,
      });
      const [trigger, dependent] = type.properties;
      await backend.putShowWhen(type.id, { [dependent]: { trigger, ...ON } });
      const dataType = await backend.createBlockListDataType('when blocks', type.id, { inline });
      const pageType = await backend.createDocumentType('when block page', { properties: [{ alias: 'blocks', dataType }] });
      const value = blockListValue([{ contentType: type.id, values: [{ alias: 'last', value: 'One' }] }]);
      const document = await backend.createPage('when block page', pageType, undefined, [{ alias: 'blocks', value }]);
      await recordProperties(page);
      await openDocument(page, document);

      await page.locator(inline ? 'umb-inline-list-block button#open-part' : 'umb-block-list-entry umb-ref-list-block').click();
      const block = page.locator(inline ? 'umb-inline-list-block' : 'umb-workspace-modal');
      await expectProperties(block, ['toggle', 'last'], ['dependent']);
      await expectNeverThere(page, 'dependent', 'toggle');

      for (let round = 1; round <= 5; round++) {
        await toggle(block).click();
        await expectProperties(block, ['toggle', 'dependent', 'last']);
        await toggle(block).click();
        await expectProperties(block, ['toggle', 'last'], ['dependent']);
      }
      const { dependent: recorded } = await recordedProperties(page);
      expect(recorded, 'once for each time the toggle was on').toEqual({ attached: 5, now: 0, most: 1 });
    });
  }

  // The dialog stays open: the server's message of the hidden property stays, and Umbraco submits no dialog with one.
  test.fixme('the dialog of a block closes when a property with a message of the server is hidden', async ({ page, backend }) => {
    test.slow();
    const type = await backend.createDocumentType('when refused', {
      properties: [
        { alias: 'toggle', dataType: await backend.findDataType('True/false') },
        // Only the server checks a pattern.
        { alias: 'dependent', pattern: '^[0-9]+$' },
        'last',
      ],
      isElement: true,
    });
    const [trigger, dependent] = type.properties;
    await backend.putShowWhen(type.id, { [dependent]: { trigger, ...ON } });
    const dataType = await backend.createBlockListDataType('when refused', type.id);
    const pageType = await backend.createDocumentType('when refused page', { properties: [{ alias: 'blocks', dataType }] });
    const values = [
      { alias: 'toggle', value: true },
      { alias: 'dependent', value: 'abc' },
    ];
    const value = blockListValue([{ contentType: type.id, values }]);
    const document = await backend.createPage('when refused page', pageType, undefined, [{ alias: 'blocks', value }]);
    await openDocument(page, document);
    await page.getByRole('button', { name: /^Save and publish/ }).click();
    await expect(notification(page, 'Document could not be published, but we saved it for you')).toBeVisible();
    await page.locator('umb-block-list-entry umb-ref-list-block').click();
    const block = page.locator('umb-workspace-modal');
    await expect(validationMessages(block, 'dependent')).toHaveCount(1);

    await toggle(block).click();
    await expectProperties(block, ['toggle', 'last'], ['dependent']);
    await block.getByTestId('workspace-action:Umb.WorkspaceAction.Block.SubmitUpdate').click();

    await expect(block).toHaveCount(0);
  });
});

test.describe('in the property settings', () => {
  /** Opens the settings of a property of the open document type, on the Rules tab. */
  async function openPropertyRules(page: Page, name: string): Promise<Locator> {
    const settings = await openPropertySettings(page, name);
    await showRules(page, settings);
    return settings;
  }

  async function showRules(page: Page, settings: Locator): Promise<void> {
    await settings.getByRole('tab', { name: 'Rules' }).click();
    await expect(showWhenBox(page)).toBeVisible();
  }

  async function submit(settings: Locator): Promise<void> {
    await settings.getByLabel('Submit').click();
    await expect(settings).toHaveCount(0);
  }

  /** Chooses the trigger, and waits until its data type is loaded: until then nothing else can be chosen. */
  async function chooseTrigger(page: Page, name: string): Promise<void> {
    await showWhenSelect(page, 'trigger').selectOption({ label: name });
    await expect(showWhenSelect(page, 'comparison')).toBeEnabled();
    // Nothing is chosen for the editor: an option that only looks chosen cannot be chosen any more.
    await expect(showWhenSelect(page, 'comparison')).toHaveValue('');
    await expect(showWhenIncomplete(page)).toBeVisible();
  }

  async function chooseComparison(page: Page, label: string): Promise<void> {
    await showWhenSelect(page, 'comparison').selectOption({ label });
  }

  const chosen = (page: Page, part: 'trigger' | 'comparison' | 'value'): Locator =>
    showWhenSelect(page, part).locator('option:checked');

  const showWhenOf = async (backend: Backend, type: DocumentType, property: string): Promise<unknown> =>
    (await backend.getRules(type.id)).properties[property]?.showWhen;

  /** Keeps the rules of a document type away from its editor until the returned function is called. */
  async function holdStoredRules(page: Page, type: DocumentType): Promise<() => void> {
    let release = (): void => {};
    const released = new Promise<void>((resolve) => (release = resolve));
    await page.route(`**/umbraco/doctyperules/api/v1/document-type/${type.id}`, async (route) => {
      if (route.request().method() === 'GET') {
        await released;
      }
      await route.fallback();
    });
    return release;
  }

  test('a rule on a toggle is saved, shows when the settings are opened again, and can be removed', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when box', {
      properties: [{ alias: 'toggle', dataType: await backend.findDataType('True/false') }, 'dependent'],
    });
    const [trigger, dependent] = type.properties;
    await openDocumentType(page, type.id);
    let settings = await openPropertyRules(page, 'dependent');
    await expect(chosen(page, 'trigger')).toHaveText('None');
    await expect(showWhenRemove(page)).toHaveCount(0);

    await chooseTrigger(page, 'toggle (toggle)');
    await chooseComparison(page, 'is on');
    await expect(showWhenIncomplete(page)).toHaveCount(0);
    await expect(showWhenRemove(page)).toBeVisible();
    await submit(settings);
    await saveWithRules(page, type.id);

    expect(await showWhenOf(backend, type, dependent)).toEqual([{ trigger, ...ON }]);

    // Again after a reload, with settings that are open before the rules are there.
    const release = await holdStoredRules(page, type);
    await page.reload();
    settings = await openPropertySettings(page, 'dependent');
    await settings.getByRole('tab', { name: 'Rules' }).click();
    await expect(settings.locator('doc-type-rules-property-rules-view')).toBeAttached();
    await page.waitForTimeout(SETTLE_MS);
    await expect(showWhenBox(page), 'no box without the stored rule').toHaveCount(0);
    release();
    await expect(chosen(page, 'trigger')).toHaveText('toggle (toggle)');
    await expect(showWhenSelect(page, 'comparison')).toBeEnabled();
    await expect(chosen(page, 'comparison')).toHaveText('is on');
    await expect(showWhenIncomplete(page)).toHaveCount(0);

    await showWhenRemove(page).click();
    await expect(chosen(page, 'trigger')).toHaveText('None');
    await expect(showWhenSelect(page, 'comparison')).toHaveCount(0);
    await submit(settings);
    await saveWithRules(page, type.id);

    expect((await backend.getRules(type.id)).properties).toEqual({});
  });

  test('a dropdown offers its options as the value', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when options', {
      properties: [
        { alias: 'colour', dataType: await backend.createDropdownDataType('when colours', ['Red', 'Green']) },
        'dependent',
      ],
    });
    const [trigger, dependent] = type.properties;
    await openDocumentType(page, type.id);
    const settings = await openPropertyRules(page, 'dependent');

    await chooseTrigger(page, 'colour (colour)');
    await chooseComparison(page, 'contains');
    await expect(showWhenIncomplete(page)).toBeVisible();
    await expect(showWhenSelect(page, 'value')).toHaveValue('');
    await expect(showWhenSelect(page, 'value').locator('option:not([hidden])')).toHaveText(['Red', 'Green']);
    await showWhenSelect(page, 'value').selectOption('Green');
    await expect(showWhenIncomplete(page)).toHaveCount(0);
    await submit(settings);
    await saveWithRules(page, type.id);

    expect(await showWhenOf(backend, type, dependent)).toEqual([{ trigger, comparison: 'contains', value: 'Green' }]);
  });

  test('a number is compared with a number', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when amount', {
      properties: [{ alias: 'amount', dataType: await backend.findDataType('Numeric') }, 'dependent'],
    });
    const [trigger, dependent] = type.properties;
    await openDocumentType(page, type.id);
    const settings = await openPropertyRules(page, 'dependent');

    await chooseTrigger(page, 'amount (amount)');
    await chooseComparison(page, 'equals');
    await expect(showWhenInput(page)).toHaveAttribute('type', 'number');
    await showWhenInput(page).fill('2.5');
    await showWhenInput(page).blur();
    await expect(showWhenIncomplete(page)).toHaveCount(0);
    await submit(settings);
    await saveWithRules(page, type.id);

    expect(await showWhenOf(backend, type, dependent)).toEqual([{ trigger, comparison: 'equals', value: '2.5' }]);
  });

  test('another trigger of the same kind keeps the rest of the rule', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when changed', {
      properties: ['one', { alias: 'two', dataType: await backend.findDataType('Textarea') }, 'dependent'],
    });
    const [one, two, dependent] = type.properties;
    await backend.putShowWhen(type.id, { [dependent]: { trigger: one, comparison: 'equals', value: 'abc' } });
    await openDocumentType(page, type.id);
    const settings = await openPropertyRules(page, 'dependent');
    await expect(showWhenInput(page)).toHaveValue('abc');
    await expect(showWhenSelect(page, 'comparison')).toBeEnabled();

    // Its data type is not loaded yet; the rule is complete when it is.
    await showWhenSelect(page, 'trigger').selectOption({ label: 'two (two)' });
    await expect(showWhenSelect(page, 'comparison')).toBeEnabled();
    await expect(chosen(page, 'comparison')).toHaveText('equals');
    await expect(showWhenInput(page)).toHaveValue('abc');
    await expect(showWhenIncomplete(page)).toHaveCount(0);
    await submit(settings);
    await saveWithRules(page, type.id);

    expect(await showWhenOf(backend, type, dependent)).toEqual([{ trigger: two, comparison: 'equals', value: 'abc' }]);
  });

  test('closing the settings without Submit discards the rule', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when closed', {
      properties: [{ alias: 'toggle', dataType: await backend.findDataType('True/false') }, 'dependent'],
    });
    await openDocumentType(page, type.id);
    let settings = await openPropertyRules(page, 'dependent');
    await chooseTrigger(page, 'toggle (toggle)');
    await chooseComparison(page, 'is on');
    await expect(showWhenRemove(page)).toBeVisible();

    await settings.getByRole('button', { name: 'Close', exact: true }).click();
    await expect(settings).toHaveCount(0);

    settings = await openPropertyRules(page, 'dependent');
    await expect(chosen(page, 'trigger')).toHaveText('None');
    await submit(settings);
    const saves = recordRulesSaves(page);
    const saved = waitForDocumentTypeSave(page, 'PUT');
    await saveButton(page).click();
    expect((await saved).status()).toBe(200);
    await page.waitForTimeout(SETTLE_MS);
    expect(saves, 'there are no rules to save').toHaveLength(0);
    expect((await backend.getRules(type.id)).properties).toEqual({});
  });

  test('a new property can depend on another new property, saved in one go', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when new', { properties: ['first'] });
    await openDocumentType(page, type.id);
    await submit(await startAddingProperty(page, 'Trigger'));
    const settings = await startAddingProperty(page, 'Dependent');
    await showRules(page, settings);

    await chooseTrigger(page, 'Trigger (trigger)');
    await chooseComparison(page, 'equals');
    await showWhenInput(page).fill('abc');
    await showWhenInput(page).blur();
    await expect(showWhenIncomplete(page)).toHaveCount(0);
    await submit(settings);
    const saved = waitForDocumentTypeSave(page, 'PUT');
    await saveWithRules(page, type.id);

    const properties: Array<{ id: string; alias: string }> = (await saved).request().postDataJSON().properties;
    const keyOf = (alias: string): string => properties.find((property) => property.alias === alias)!.id;
    expect((await backend.getRules(type.id)).properties).toEqual({
      [keyOf('dependent')]: { showWhen: [{ trigger: keyOf('trigger'), comparison: 'equals', value: 'abc' }] },
    });
  });

  test('properties that would hide each other are refused with a message that names them', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when cycle', { properties: ['alpha', 'beta'] });
    await openDocumentType(page, type.id);
    for (const [property, trigger] of [['alpha', 'beta'], ['beta', 'alpha']]) {
      const settings = await openPropertyRules(page, property);
      await chooseTrigger(page, `${trigger} (${trigger})`);
      await chooseComparison(page, 'is not empty');
      await expect(showWhenIncomplete(page)).toHaveCount(0);
      await submit(settings);
    }

    const refused = waitForRulesSave(page, type.id);
    await saveButton(page).click();

    expect((await refused).status()).toBe(400);
    const message = notification(page, 'These properties would hide each other.');
    await expect(message).toContainText("'alpha'");
    await expect(message).toContainText("'beta'");
    expect((await backend.getRules(type.id)).properties).toEqual({});
  });

  test('deleting the trigger removes the rule, and other rules can still be saved', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when deleted', { properties: ['trigger', 'dependent'] });
    const [trigger, dependent] = type.properties;
    await backend.putShowWhen(type.id, { [dependent]: { trigger, comparison: 'isNotEmpty' } });
    await openDocumentType(page, type.id);
    // The rules are loaded before the trigger goes.
    await rulesTab(page).click();
    await expect(displaySwitch(page, 'preview')).toBeVisible();
    await page.getByRole('tab', { name: 'Design', exact: true }).click();
    const saves = recordRulesSaves(page);

    await deleteProperty(page, 'trigger');
    const saved = waitForDocumentTypeSave(page, 'PUT');
    await saveButton(page).click();
    expect((await saved).status()).toBe(200);
    await page.waitForTimeout(SETTLE_MS);
    expect(saves, 'the server removed the rule itself').toHaveLength(0);
    expect((await backend.getRules(type.id)).properties).toEqual({});

    await rulesTab(page).click();
    await displaySwitch(page, 'preview').click();
    await saveWithRules(page, type.id);
    await expect(page.locator('uui-toast-notification[color="danger"]')).toHaveCount(0);

    const rules = await backend.getRules(type.id);
    expect(rules.document).toEqual({ hidePreview: true });
    expect(rules.properties).toEqual({});
  });

  test('a rule that no longer fits its trigger shows what is stored and can be changed', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when stale', { properties: ['trigger', 'dependent'] });
    const [trigger, dependent] = type.properties;
    await backend.putShowWhen(type.id, { [dependent]: { trigger, comparison: 'equals', value: 'abc' } });
    await backend.changeDataType(type, trigger, await backend.findDataType('True/false'));
    await openDocumentType(page, type.id);
    const settings = await openPropertyRules(page, 'dependent');

    await expect(showWhenSelect(page, 'comparison')).toBeEnabled();
    await expect(chosen(page, 'comparison')).toHaveText('equals (not available)');
    await expect(showWhenStale(page)).toBeVisible();
    await expect(showWhenIncomplete(page)).toHaveCount(0);

    await chooseComparison(page, 'is on');
    await expect(showWhenStale(page)).toHaveCount(0);
    await expect(chosen(page, 'comparison')).toHaveText('is on');
    await submit(settings);
    await saveWithRules(page, type.id);

    expect(await showWhenOf(backend, type, dependent)).toEqual([{ trigger, ...ON }]);
  });

  test('a mandatory property has a text in place of the rule', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when mandatory', {
      properties: ['trigger', { alias: 'needed', mandatory: true }],
    });
    await openDocumentType(page, type.id);

    await openPropertyRules(page, 'needed');

    await expect(showWhenBox(page).getByTestId('dtr-not-available')).toHaveText('Not available for a mandatory property.');
    await expect(showWhenSelect(page, 'trigger')).toHaveCount(0);
  });

  test('a property of an element type can have the rule', async ({ page, backend }) => {
    const type = await backend.createDocumentType('when element', {
      properties: [{ alias: 'toggle', dataType: await backend.findDataType('True/false') }, 'dependent'],
      isElement: true,
    });
    const [trigger, dependent] = type.properties;
    await openDocumentType(page, type.id);
    const settings = await openPropertyRules(page, 'dependent');

    await chooseTrigger(page, 'toggle (toggle)');
    await chooseComparison(page, 'is off');
    await submit(settings);
    await saveWithRules(page, type.id);

    expect(await showWhenOf(backend, type, dependent)).toEqual([{ trigger, comparison: 'equals', value: 'false' }]);
  });
});
