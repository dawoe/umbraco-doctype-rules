// "Mandatory when" in a real backoffice: a property that must be filled while another property has a value, on pages and
// in blocks, and the box in the property settings that makes the rule.
//
// Every type has a toggle `showButton`, a textbox `buttonText` that is mandatory while the toggle is on, and `last`, which
// is always there. A property without a mark looks the same before the rules arrived, so every check of an absence comes
// after something that proves they did.
import {
  blockGridValue,
  blockListValue,
  containerRow,
  contentProperty,
  expect,
  hideForGroups,
  mandatoryMarker,
  mandatoryWhenBox,
  mandatoryWhenIncomplete,
  mandatoryWhenRemove,
  mandatoryWhenSelect,
  nameInput,
  notification,
  openDocument,
  openDocumentType,
  openPropertySettings,
  readOnlyForGroups,
  rulesTab,
  saveButton,
  saveWithRules,
  test,
  userGroupOption,
  validationMessages,
  waitForEffectiveRules,
  type Backend,
  type BlockDefinition,
  type Document,
  type DocumentType,
  type DocumentTypeOptions,
  type Language,
  type MandatoryWhen,
  type PropertyValue,
  type ShowWhen,
} from './helpers';
import type { Locator, Page } from '@playwright/test';
import { randomUUID } from 'crypto';

const ON = { comparison: 'equals', value: 'true' } as const;
const REQUIRED_TEXT = 'Value cannot be empty';
const REFUSED_TEXT = 'Document could not be published, but we saved it for you';
/** Time for Umbraco to go over the properties once more, for a check that nothing comes back. */
const SETTLE_MS = 1000;

const input = (root: Page | Locator, alias: string): Locator => contentProperty(root, alias).locator('input');
const toggle = (root: Page | Locator, alias = 'showButton'): Locator => contentProperty(root, alias).locator('uui-toggle');
const contentTab = (root: Page | Locator, name: string): Locator => root.getByTestId(`content-tab:tab/${name.toLowerCase()}`);
const tabBadge = (root: Page | Locator, name: string): Locator => contentTab(root, name).locator('umb-badge');
const publishButton = (page: Page): Locator => page.getByRole('button', { name: /^Save and publish/ });

test.beforeEach(() => test.slow());
// A click that cannot be done says so, instead of using up the time of the test.
test.use({ actionTimeout: 30_000 });

type ButtonTypeOptions = {
  /** The toggle on the tab "One" and the textbox on the tab "Two". */
  tabs?: boolean;
  isElement?: boolean;
  /** The data type of `buttonText`, when it is not a textbox. */
  dataType?: string;
  /** The toggle, the textbox and `last` have a value per language. */
  variesByCulture?: boolean;
};

/** The type of the tests, with its rule. */
async function createButtonType(
  backend: Backend,
  purpose: string,
  { tabs = false, isElement = false, dataType, variesByCulture = false }: ButtonTypeOptions = {},
): Promise<DocumentType> {
  const inTab = (name: string) => ({ variesByCulture, ...(tabs && { container: name }) });
  const type = await backend.createDocumentType(purpose, {
    ...(tabs && {
      containers: [
        { name: 'One', type: 'Tab' },
        { name: 'Two', type: 'Tab' },
      ],
    }),
    properties: [
      { alias: 'showButton', dataType: await backend.findDataType('True/false'), ...inTab('One') },
      { alias: 'buttonText', dataType, ...inTab('Two') },
      { alias: 'last', ...inTab('Two') },
    ],
    isElement,
    variesByCulture,
  });
  await backend.putMandatoryWhen(type.id, { [type.properties[1]]: { trigger: type.properties[0], ...ON } });
  return type;
}

const switchedOn: PropertyValue = { alias: 'showButton', value: true };

async function openTab(root: Page | Locator, name: 'One' | 'Two'): Promise<void> {
  await contentTab(root, name).click();
  await expect(contentProperty(root, name === 'One' ? 'showButton' : 'last')).toBeVisible();
}

async function expectMandatory(root: Page | Locator, alias = 'buttonText'): Promise<void> {
  await expect(mandatoryMarker(root, alias), `${alias} has the marker`).toBeVisible();
}

async function expectNotMandatory(root: Page | Locator, alias = 'buttonText'): Promise<void> {
  await expect(contentProperty(root, alias)).toBeVisible();
  await expect(mandatoryMarker(root, alias), `${alias} has no marker`).toHaveCount(0);
}

/** One message, also after Umbraco went over the field once more. */
async function expectRequiredMessage(root: Page | Locator, alias = 'buttonText', text = REQUIRED_TEXT): Promise<void> {
  await expect(validationMessages(root, alias)).toHaveText([text]);
  await root.locator('*').first().page().waitForTimeout(SETTLE_MS);
  await expect(validationMessages(root, alias)).toHaveText([text]);
}

/** Nothing on the field, also after Umbraco went over it once more. */
async function expectNoMessage(root: Page | Locator, alias = 'buttonText'): Promise<void> {
  await expect(contentProperty(root, alias)).toBeVisible();
  await root.locator('*').first().page().waitForTimeout(SETTLE_MS);
  await expect(validationMessages(root, alias)).toHaveCount(0);
}

/** The state of a page, or of one language of it. */
async function stateOf(backend: Backend, document: Document, language?: Language): Promise<string> {
  const variants: Array<{ state: string; culture?: string | null }> = (await backend.getDocument(document)).variants;
  return variants.find(({ culture }) => !language || culture === language.isoCode)!.state;
}

const waitForSave = (page: Page, document: Document) =>
  page.waitForResponse(
    (response) => response.request().method() === 'PUT' && response.url().endsWith(`/document/${document.id}`),
    { timeout: 20_000 },
  );

const waitForPublish = (page: Page, document: Document) =>
  page.waitForResponse(
    (response) =>
      response.request().method() === 'PUT' && new RegExp(`/document/${document.id}/(update-and-)?publish$`).test(response.url()),
    { timeout: 20_000 },
  );

/** "Save and publish", for a page with languages only of the given one. */
async function clickPublish(page: Page, language?: Language): Promise<void> {
  await publishButton(page).click();
  if (language) {
    const modal = page.locator('umb-content-publish-modal');
    await expect(modal).toBeVisible();
    const languages = modal.locator('uui-menu-item');
    for (const item of await languages.all()) {
      const isWanted = (await item.textContent())!.includes(language.name);
      if (isWanted !== ((await item.getAttribute('selected')) !== null)) {
        await item.click();
      }
    }
    await modal.getByRole('button', { name: /^Save and publish/ }).click();
  }
}

/** Tries to publish: the page is saved, the editor is told that it is not published, and it is not. */
async function publishRefused(page: Page, backend: Backend, document: Document, language?: Language): Promise<void> {
  const saved = waitForSave(page, document);
  await clickPublish(page, language);
  expect((await saved).status()).toBe(200);
  const refusal = notification(page, REFUSED_TEXT);
  await expect(refusal).toBeVisible();
  expect(await stateOf(backend, document, language)).toBe('Draft');
  // The next refusal must have a notification of its own.
  await refusal.locator('#close').click();
  await expect(refusal).toHaveCount(0);
}

async function publishAccepted(page: Page, backend: Backend, document: Document, language?: Language): Promise<void> {
  const published = waitForPublish(page, document);
  await clickPublish(page, language);
  expect((await published).status()).toBe(200);
  await expect(notification(page, REFUSED_TEXT)).toHaveCount(0);
  expect(await stateOf(backend, document, language)).toBe('Published');
}

test.describe('on a page', () => {
  test('a page is not published while the text is empty and the toggle is on, and the draft is saved', async ({
    page,
    backend,
  }) => {
    const type = await createButtonType(backend, 'must refuse');
    const document = await backend.createPage('must refuse', type);
    await openDocument(page, document);
    await toggle(page).click();
    await expectMandatory(page);
    await expect(validationMessages(page, 'buttonText')).toHaveCount(0);

    await publishRefused(page, backend, document);

    await expectMandatory(page);
    await expectRequiredMessage(page);
    await page.reload();
    await expect(toggle(page).locator('input')).toBeChecked();
    await expectMandatory(page);
  });

  test('a page is published with the toggle off, and with the toggle on and a text', async ({ page, backend }) => {
    const type = await createButtonType(backend, 'must accept');
    const off = await backend.createPage('must accept off', type, undefined, [{ alias: 'showButton', value: false }]);
    const filled = await backend.createPage('must accept text', type, undefined, [switchedOn]);

    const rules = waitForEffectiveRules(page);
    await openDocument(page, off);
    await rules;
    await expectNotMandatory(page);
    await publishAccepted(page, backend, off);

    await openDocument(page, filled);
    await expectMandatory(page);
    await input(page, 'buttonText').fill('Read more');
    await publishAccepted(page, backend, filled);
  });

  test('Save alone saves the page and refuses nothing', async ({ page, backend }) => {
    const type = await createButtonType(backend, 'must save');
    const document = await backend.createPage('must save', type);
    await openDocument(page, document);
    await toggle(page).click();
    await expectMandatory(page);

    const saved = waitForSave(page, document);
    await saveButton(page).click();

    expect((await saved).status()).toBe(200);
    await page.waitForTimeout(SETTLE_MS);
    await expect(page.locator('uui-toast-notification')).toHaveCount(0);
    expect((await backend.getDocument(document)).values).toMatchObject([{ alias: 'showButton', value: true }]);
  });

  test('the marker comes and goes with the toggle, without a save', async ({ page, backend }) => {
    const type = await createButtonType(backend, 'must follow');
    const document = await backend.createPage('must follow', type);
    await openDocument(page, document);

    for (let round = 1; round <= 5; round++) {
      await toggle(page).click();
      await expectMandatory(page);
      await toggle(page).click();
      await expectNotMandatory(page);
    }
  });

  test('a property that "show only when" hides is not mandatory', async ({ page, backend }) => {
    const { document } = await createPageWithBothRules(backend, 'must hidden', [switchedOn]);
    await openDocument(page, document);
    await expect(contentProperty(page, 'last')).toBeVisible();
    await expect(contentProperty(page, 'buttonText')).toHaveCount(0);

    await publishAccepted(page, backend, document);
  });

  test('a property that "show only when" hides after a refused publish no longer stops the page', async ({ page, backend }) => {
    const { document } = await createPageWithBothRules(backend, 'must hide', [switchedOn, { alias: 'showText', value: true }]);
    await openDocument(page, document);
    await expectMandatory(page);
    await publishRefused(page, backend, document);
    await expectRequiredMessage(page);

    await toggle(page, 'showText').click();
    await expect(contentProperty(page, 'buttonText')).toHaveCount(0);

    await publishAccepted(page, backend, document);
  });

  /** `buttonText` is there while `showText` is on, and mandatory while `showButton` is on. */
  async function createPageWithBothRules(backend: Backend, purpose: string, values: PropertyValue[]) {
    const dataType = await backend.findDataType('True/false');
    const type = await backend.createDocumentType(purpose, {
      properties: [{ alias: 'showButton', dataType }, { alias: 'showText', dataType }, 'buttonText', 'last'],
    });
    const [showButton, showText, buttonText] = type.properties;
    const mandatoryWhen: MandatoryWhen[] = [{ trigger: showButton, ...ON }];
    const showWhen: ShowWhen[] = [{ trigger: showText, ...ON }];
    await backend.putRules(type.id, { properties: { [buttonText]: { mandatoryWhen, showWhen } } });
    return { type, document: await backend.createPage(purpose, type, undefined, values) };
  }

  test('after a refused publish, another page of the type in the same editor has no message and is published', async ({
    page,
    backend,
  }) => {
    const type = await createButtonType(backend, 'must other', { tabs: true });
    const refused = await backend.createPage('must other refused', type, undefined, [switchedOn]);
    const other = await backend.createPage('must other', type, undefined, [switchedOn, { alias: 'buttonText', value: 'Read more' }]);
    await openDocument(page, refused);
    await expect(toggle(page)).toBeVisible();
    await publishRefused(page, backend, refused);
    await expect(tabBadge(page, 'Two')).toHaveText('!');

    // Through the tree: Umbraco keeps the editor and its contexts.
    await page.getByRole('link', { name: other.name, exact: true }).click();
    await expect(nameInput(page)).toHaveValue(other.name);

    await expect(tabBadge(page, 'Two')).toHaveCount(0);
    await openTab(page, 'Two');
    await expectMandatory(page);
    await expect(validationMessages(page, 'buttonText')).toHaveCount(0);
    await publishAccepted(page, backend, other);
  });
});

test.describe('on another tab of a page', () => {
  async function openTabbedPage(page: Page, backend: Backend, purpose: string, dataType?: string): Promise<Document> {
    const type = await createButtonType(backend, purpose, { tabs: true, dataType });
    const document = await backend.createPage(purpose, type);
    const rules = waitForEffectiveRules(page);
    await openDocument(page, document);
    await rules;
    await toggle(page).click();
    return document;
  }

  /** Publishes with the empty text on the screen, and goes back to the tab with the toggle. */
  async function refuseOnTabTwo(page: Page, backend: Backend, document: Document): Promise<void> {
    await openTab(page, 'Two');
    await expectMandatory(page);
    await publishRefused(page, backend, document);
    await expectRequiredMessage(page);
    await openTab(page, 'One');
    await expect(tabBadge(page, 'Two')).toHaveText('!');
  }

  test('a tab that was never opened gets a badge at the publish, and its field one message until it is filled', async ({
    page,
    backend,
  }) => {
    const document = await openTabbedPage(page, backend, 'must tab');
    // The rules are there and the toggle is on, and still there is nothing to see before the attempt to publish.
    await page.waitForTimeout(SETTLE_MS);
    await expect(tabBadge(page, 'Two')).toHaveCount(0);

    await publishRefused(page, backend, document);

    await expect(tabBadge(page, 'Two')).toHaveText('!');
    await openTab(page, 'Two');
    await expectMandatory(page);
    await expectRequiredMessage(page);
    await input(page, 'buttonText').fill('Read more');
    await expect(validationMessages(page, 'buttonText')).toHaveCount(0);
    await publishAccepted(page, backend, document);
  });

  test('the page is published when the toggle goes off after a refused publish', async ({ page, backend }) => {
    const document = await openTabbedPage(page, backend, 'must tab off');
    await refuseOnTabTwo(page, backend, document);

    await toggle(page).click();

    await expect(tabBadge(page, 'Two')).toHaveCount(0);
    await publishAccepted(page, backend, document);
  });

  test('the page is published when the text is filled after a refused publish and a visit to the other tab', async ({
    page,
    backend,
  }) => {
    const document = await openTabbedPage(page, backend, 'must tab fill');
    await refuseOnTabTwo(page, backend, document);

    await openTab(page, 'Two');
    await expectRequiredMessage(page);
    await input(page, 'buttonText').fill('Read more');

    await expect(validationMessages(page, 'buttonText')).toHaveCount(0);
    await publishAccepted(page, backend, document);
  });

  test('the marker is still there after a visit to the other tab', async ({ page, backend }) => {
    await openTabbedPage(page, backend, 'must tab marker');

    for (let round = 1; round <= 3; round++) {
      await openTab(page, 'Two');
      await expectMandatory(page);
      await expect(validationMessages(page, 'buttonText')).toHaveCount(0);
      await openTab(page, 'One');
    }
    await toggle(page).click();
    await openTab(page, 'Two');
    await expectNotMandatory(page);
  });

  test('a rich text that was cleared stops the page until the toggle goes off', async ({ page, backend }) => {
    const document = await openTabbedPage(page, backend, 'must rich text', await backend.findDataType('Richtext editor'));
    await openTab(page, 'Two');
    await expectMandatory(page);
    const editor = contentProperty(page, 'buttonText').locator('[contenteditable="true"]');
    await editor.click();
    await page.keyboard.type('Read more');
    await expect(editor).toHaveText('Read more');
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.press('Delete');
    await expect(editor).toHaveText('');
    await publishRefused(page, backend, document);
    await expect(validationMessages(page, 'buttonText')).toHaveCount(1);

    await openTab(page, 'One');
    await toggle(page).click();

    await expect(tabBadge(page, 'Two')).toHaveCount(0);
    await publishAccepted(page, backend, document);
  });

  test('tags that were removed again are empty, also when their tab is not open', async ({ page, backend }) => {
    const document = await openTabbedPage(page, backend, 'must tags', await backend.findDataType('Tags'));
    await openTab(page, 'Two');
    await expectMandatory(page);
    const tags = contentProperty(page, 'buttonText');
    await tags.locator('#main-tag').click();
    await tags.locator('#tag-input').fill('news');
    await tags.locator('#tag-input').press('Enter');
    await expect(tags.locator('uui-tag.tag')).toHaveText(['news']);
    await tags.locator('uui-tag.tag uui-icon').click();
    await expect(tags.locator('uui-tag.tag')).toHaveCount(0);
    await openTab(page, 'One');

    await publishRefused(page, backend, document);

    await expect(tabBadge(page, 'Two')).toHaveText('!');
    await openTab(page, 'Two');
    await publishRefused(page, backend, document);
    await expectRequiredMessage(page);
  });

  // Umbraco's tags editor says nothing itself before the next publish.
  test('empty tags on a tab that was never opened have a message when it is opened', async ({ page, backend }) => {
    const document = await openTabbedPage(page, backend, 'must tags closed', await backend.findDataType('Tags'));
    await publishRefused(page, backend, document);
    await expect(tabBadge(page, 'Two')).toHaveText('!');

    await openTab(page, 'Two');

    await expectMandatory(page);
    await expectRequiredMessage(page);
  });

  // The tags editor has said it itself then. Umbraco keeps that while the tab is closed, and 17.9 takes it away when the
  // tab is opened, after which the editor says nothing.
  for (const { when, publishes } of [
    { when: 'when their tab is closed and opened', publishes: false },
    { when: 'after a refused publish from another tab', publishes: true },
  ]) {
    test(`empty tags keep their message ${when}`, async ({ page, backend }) => {
      const document = await openTabbedPage(page, backend, 'must tags again', await backend.findDataType('Tags'));
      await openTab(page, 'Two');
      await expectMandatory(page);
      await publishRefused(page, backend, document);
      await publishRefused(page, backend, document);
      await expectRequiredMessage(page);
      await openTab(page, 'One');
      if (publishes) {
        await publishRefused(page, backend, document);
      }

      await openTab(page, 'Two');
      await expectMandatory(page);
      await expectRequiredMessage(page);

      // The tab that is open has no badge.
      await openTab(page, 'One');
      await expect(tabBadge(page, 'Two')).toHaveText('!');
    });
  }

  // Umbraco's upload editor has no check of its own.
  test('an empty upload field on the screen is marked by a refused publish, until the toggle goes off', async ({
    page,
    backend,
  }) => {
    const document = await openTabbedPage(page, backend, 'must upload', await backend.findDataType('Upload File'));
    await openTab(page, 'Two');
    await expectMandatory(page);

    await publishRefused(page, backend, document);
    await expectRequiredMessage(page);

    // Its tab is closed and opened again.
    await openTab(page, 'One');
    await expect(tabBadge(page, 'Two')).toHaveText('!');
    await openTab(page, 'Two');
    await expectRequiredMessage(page);

    await openTab(page, 'One');
    await toggle(page).click();
    await expect(tabBadge(page, 'Two')).toHaveCount(0);
    await openTab(page, 'Two');
    await expectNotMandatory(page);
    await expectNoMessage(page);
    await publishAccepted(page, backend, document);
  });

  test('an editor with its own text for a missing value keeps that as its only message', async ({ page, backend }) => {
    const dataType = await backend.findDataType('Dropdown multiple');
    const document = await openTabbedPage(page, backend, 'must own text', dataType);
    await openTab(page, 'Two');
    await expectMandatory(page);

    await publishRefused(page, backend, document);
    await expectRequiredMessage(page, 'buttonText', 'Please select an item in the list.');
    await publishRefused(page, backend, document);
    await expectRequiredMessage(page, 'buttonText', 'Please select an item in the list.');

    await openTab(page, 'One');
    await openTab(page, 'Two');
    await expectRequiredMessage(page, 'buttonText', 'Please select an item in the list.');
  });
});

test.describe('in two languages', () => {
  const variantSelector = (page: Page): Locator => page.locator('umb-document-workspace-split-view-variant-selector');

  async function openVariantMenu(page: Page, language: Language): Promise<Locator> {
    await variantSelector(page).locator('#toggle').click();
    const variant = page.locator('.culture-variant').filter({ hasText: language.name });
    await expect(variant).toBeVisible();
    return variant;
  }

  /** Shows another language of the open page. */
  async function switchTo(page: Page, language: Language): Promise<void> {
    await (await openVariantMenu(page, language)).locator('.switch-button').click();
    await expect(variantSelector(page).locator('#toggle')).toContainText(language.name);
  }

  /** A page whose toggle is on in the second language only, with no text in either. */
  async function openPageInTwoLanguages(page: Page, backend: Backend, purpose: string, tabs: boolean) {
    const languages = await backend.createSecondLanguage();
    const cultures = [languages.first.isoCode, languages.second.isoCode];
    const type = await createButtonType(backend, purpose, { tabs, variesByCulture: true });
    const values = cultures.flatMap((culture, index) => [
      { alias: 'showButton', value: index === 1, culture },
      { alias: 'last', value: `Last ${index + 1}`, culture },
    ]);
    const document = await backend.createPage(purpose, type, undefined, values, cultures);
    const rules = waitForEffectiveRules(page);
    await openDocument(page, document);
    await rules;
    await expect(toggle(page)).toBeVisible();
    return { document, ...languages };
  }

  test('the first is published, and the second is refused with a mark on its side only', async ({ page, backend }) => {
    const { document, first, second } = await openPageInTwoLanguages(page, backend, 'must languages', false);
    await expectNotMandatory(page);
    await publishAccepted(page, backend, document, first);

    await (await openVariantMenu(page, second)).hover();
    await page.locator('.culture-variant').filter({ hasText: second.name }).locator('.split-view').click();
    const sides = page.locator('umb-workspace-split-view');
    await expect(sides).toHaveCount(2);
    const [left, right] = [sides.nth(0), sides.nth(1)];
    await expect(input(left, 'last')).toHaveValue('Last 1');
    await expect(input(right, 'last')).toHaveValue('Last 2');
    await expectMandatory(right);
    await expectNotMandatory(left);

    await publishRefused(page, backend, document, second);

    await expectRequiredMessage(right);
    await expectNoMessage(left);
    await input(right, 'buttonText').fill('Read more');
    await publishAccepted(page, backend, document, second);
  });

  test('a tab that is not open is marked in the refused language and not in the other', async ({ page, backend }) => {
    const { document, first, second } = await openPageInTwoLanguages(page, backend, 'must language tab', true);
    await publishAccepted(page, backend, document, first);
    await switchTo(page, second);
    await expect(toggle(page).locator('input')).toBeChecked();

    await publishRefused(page, backend, document, second);

    await expect(tabBadge(page, 'Two')).toHaveText('!');
    await switchTo(page, first);
    await expect(toggle(page).locator('input')).not.toBeChecked();
    await expect(tabBadge(page, 'Two')).toHaveCount(0);
    await openTab(page, 'Two');
    await expectNotMandatory(page);
    await expectNoMessage(page);

    await switchTo(page, second);
    await openTab(page, 'Two');
    await expectMandatory(page);
    await expectRequiredMessage(page);
    await input(page, 'buttonText').fill('Read more');
    await publishAccepted(page, backend, document, second);
  });
});

type Part = 'content' | 'settings';

const dialog = (page: Page): Locator => page.locator('umb-workspace-modal');
const inlineBlock = (page: Page): Locator => page.locator('umb-inline-list-block');
const blockEntry = (page: Page): Locator => page.locator('umb-block-list-entry');

test.describe('in a block', () => {
  /** A page with one block; the content and the settings of the block both have the rule. */
  async function createBlockPage(
    backend: Backend,
    purpose: string,
    { inline = false, tabs = false, on = [] }: { inline?: boolean; tabs?: boolean; on?: Part[] } = {},
  ): Promise<Document> {
    const content = await createButtonType(backend, `${purpose} content`, { isElement: true, tabs });
    const settings = await createButtonType(backend, `${purpose} settings`, { isElement: true, tabs });
    const dataType = await backend.createBlockListDataType(purpose, content.id, { inline, settings: settings.id });
    const type = await backend.createDocumentType(purpose, { properties: [{ alias: 'blocks', dataType }] });
    const part = (element: DocumentType, name: Part) => ({
      contentType: element.id,
      values: [
        { alias: 'showButton', value: on.includes(name) },
        { alias: 'last', value: name },
      ],
    });
    const value = blockListValue([{ ...part(content, 'content'), settings: part(settings, 'settings') }]);
    return backend.createPage(purpose, type, undefined, [{ alias: 'blocks', value }]);
  }

  /** Opens the content or the settings of the block; only the content of an inline block is not in a dialog. */
  async function openPart(page: Page, inline: boolean, part: Part): Promise<Locator> {
    if (inline && part === 'content') {
      await inlineBlock(page).locator('button#open-part').click();
      return inlineBlock(page);
    }
    await blockEntry(page).hover();
    await blockEntry(page).locator(`uui-button[label="${part === 'content' ? 'Edit' : 'Settings'}"]`).click();
    await expect(input(dialog(page), 'last').or(toggle(dialog(page))).first()).toBeVisible();
    return dialog(page);
  }

  const submitButton = (page: Page): Locator =>
    dialog(page).getByTestId('workspace-action:Umb.WorkspaceAction.Block.SubmitUpdate');

  async function submitBlock(page: Page): Promise<void> {
    await submitButton(page).click();
    await expect(dialog(page)).toHaveCount(0);
  }

  const expectBlockMarked = (page: Page, part: Part): Promise<void> =>
    expect(blockEntry(page), `the ${part} of the block are marked`).toHaveAttribute(`${part}-invalid`, '');
  const expectBlockNotMarked = async (page: Page): Promise<void> => {
    await expect(blockEntry(page)).not.toHaveAttribute('content-invalid');
    await expect(blockEntry(page)).not.toHaveAttribute('settings-invalid');
  };

  for (const inline of [true, false]) {
    for (const part of ['content', 'settings'] as const) {
      const isDialog = !inline || part === 'settings';

      test(`the ${part} of a block ${inline ? 'that is edited inline' : 'in its dialog'} follow the toggle`, async ({
        page,
        backend,
      }) => {
        const document = await createBlockPage(backend, 'must block', { inline });
        await openDocument(page, document);
        const block = await openPart(page, inline, part);
        for (let round = 1; round <= 3; round++) {
          await toggle(block).click();
          await expectMandatory(block);
          await toggle(block).click();
          await expectNotMandatory(block);
        }
        await toggle(block).click();
        await expectMandatory(block);
        await expect(validationMessages(block, 'buttonText')).toHaveCount(0);

        // Umbraco keeps a dialog open while something in it is missing, so there is no page to publish yet.
        await (isDialog ? submitButton(page).click() : publishRefused(page, backend, document));

        await expectRequiredMessage(block);
        if (!isDialog) {
          await expectBlockMarked(page, part);
        }
        await toggle(block).click();
        await expectNotMandatory(block);
        if (isDialog) {
          await submitBlock(page);
        }
        await publishAccepted(page, backend, document);
        await expectBlockNotMarked(page);
        if (!isDialog) {
          await expectNoMessage(block);
        }
      });
    }
  }

  for (const part of ['content', 'settings'] as const) {
    test(`a block that was never opened stops the page, and its ${part} are marked until they are filled`, async ({
      page,
      backend,
    }) => {
      const document = await createBlockPage(backend, 'must closed block', { on: [part] });
      const rules = waitForEffectiveRules(page);
      await openDocument(page, document);
      await rules;
      await expect(blockEntry(page)).toBeVisible();
      await expectBlockNotMarked(page);

      await publishRefused(page, backend, document);

      await expectBlockMarked(page, part);
      const block = await openPart(page, false, part);
      await expectMandatory(block);
      await expectRequiredMessage(block);
      await input(block, 'buttonText').fill('Read more');
      await expectNoMessage(block);
      await submitBlock(page);
      await expectBlockNotMarked(page);
      await publishAccepted(page, backend, document);
    });

    test(`the ${part} dialog of a block closes when the toggle goes off on another tab after it was refused`, async ({
      page,
      backend,
    }) => {
      const document = await createBlockPage(backend, 'must dialog tabs', { tabs: true });
      await openDocument(page, document);
      const block = await openPart(page, false, part);
      await toggle(block).click();
      await openTab(block, 'Two');
      await expectMandatory(block);
      await submitButton(page).click();
      await expectRequiredMessage(block);

      await openTab(block, 'One');
      await toggle(block).click();

      await submitBlock(page);
      await publishAccepted(page, backend, document);
    });

    // Umbraco does not close a dialog with a message, and the server's would stay.
    test(`the ${part} dialog of a block closes when the toggle goes off after the page was refused`, async ({
      page,
      backend,
    }) => {
      const document = await createBlockPage(backend, 'must dialog refused', { on: [part] });
      await openDocument(page, document);
      await publishRefused(page, backend, document);
      const block = await openPart(page, false, part);
      await expectRequiredMessage(block);

      await toggle(block).click();
      await expectNotMandatory(block);

      await submitBlock(page);
      await publishAccepted(page, backend, document);
    });
  }

  test('the message in an inline block goes when the toggle goes off', async ({ page, backend }) => {
    const document = await createBlockPage(backend, 'must block message', { inline: true, on: ['content'] });
    await openDocument(page, document);
    const block = await openPart(page, true, 'content');
    await expectMandatory(block);
    await publishRefused(page, backend, document);
    await expectRequiredMessage(block);

    await toggle(block).click();
    await expectNotMandatory(block);

    await expectNoMessage(block);
    await expectBlockNotMarked(page);
  });

  test('the page is published when the toggle of an inline block goes off on another tab after a refused publish', async ({
    page,
    backend,
  }) => {
    const document = await createBlockPage(backend, 'must inline tabs', { inline: true, tabs: true });
    await openDocument(page, document);
    const block = await openPart(page, true, 'content');
    await toggle(block).click();
    await openTab(block, 'Two');
    await expectMandatory(block);
    await publishRefused(page, backend, document);
    await expectRequiredMessage(block);
    await expectBlockMarked(page, 'content');

    await openTab(block, 'One');
    await toggle(block).click();

    await publishAccepted(page, backend, document);
    await expectBlockNotMarked(page);
  });

  test("a toggle that is off in a block counts as empty in the backoffice, as with Umbraco's own mandatory", async ({
    page,
    backend,
  }) => {
    const dataType = await backend.findDataType('True/false');
    const element = await createButtonType(backend, 'must block toggle', { isElement: true, dataType });
    const values = [switchedOn, { alias: 'buttonText', value: false }];
    const document = await createPageWithBlocks(backend, 'must block toggle', element, [{ contentType: element.id, values }]);
    await openDocument(page, document);
    const block = await openPart(page, true, 'content');
    await expectMandatory(block);

    await publishRefused(page, backend, document);

    await expectBlockMarked(page, 'content');
    await expectRequiredMessage(block);
    await toggle(block, 'buttonText').click();
    await publishAccepted(page, backend, document);
  });

  // The next three pin limits, so that a new version of Umbraco or of the rule that changes them is noticed.
  test('limit: with a block before it that is not exposed, Umbraco marks the wrong block', async ({ page, backend }) => {
    const element = await createButtonType(backend, 'must wrong block', { isElement: true });
    const document = await createPageWithBlocks(
      backend,
      'must wrong block',
      element,
      [
        { contentType: element.id, values: [switchedOn, { alias: 'buttonText', value: 'Read more' }] },
        { contentType: element.id, values: [switchedOn] },
      ],
      1,
    );
    await openDocument(page, document);
    await expect(blockEntry(page)).toHaveCount(2);

    await publishRefused(page, backend, document);

    await expect(blockEntry(page).nth(0)).toHaveAttribute('content-invalid', '');
    await expect(blockEntry(page).nth(1)).not.toHaveAttribute('content-invalid');
  });

  test('limit: a shared block stops the first publish of a second language without a mark', async ({ page, backend }) => {
    const { first, second } = await backend.createSecondLanguage();
    const element = await createButtonType(backend, 'must shared block', { isElement: true });
    const dataType = await backend.createBlockListDataType('must shared block', element.id);
    const type = await backend.createDocumentType('must shared block', {
      properties: [
        { alias: 'blocks', dataType },
        { alias: 'title', variesByCulture: true },
      ],
      variesByCulture: true,
    });
    const value = blockListValue([{ contentType: element.id, values: [switchedOn] }]);
    const cultures = [first.isoCode, second.isoCode];
    const document = await backend.createPage('must shared block', type, undefined, [{ alias: 'blocks', value }], cultures);
    await openDocument(page, document);
    await expect(blockEntry(page)).toBeVisible();

    await expectRefusedWithoutMark(page, backend, document, second);

    await expectBlockNotMarked(page);
    // With the default language Umbraco does look at the block.
    await publishRefused(page, backend, document, first);
    await expectBlockMarked(page, 'content');
  });

  test('limit: the settings of a block in a grid area stop the page without a mark', async ({ page, backend }) => {
    const content = await createButtonType(backend, 'must area content', { isElement: true });
    const settings = await createButtonType(backend, 'must area settings', { isElement: true });
    const area = randomUUID();
    const dataType = await backend.createBlockGridDataType('must area', content.id, { settings: settings.id, area });
    const type = await backend.createDocumentType('must area', { properties: [{ alias: 'blocks', dataType }] });
    const block = (isOn: boolean) => ({
      contentType: content.id,
      values: [],
      settings: { contentType: settings.id, values: isOn ? [switchedOn] : [] },
    });
    const value = blockGridValue([block(false), block(true)]) as {
      layout: Record<string, Array<{ areas: Array<{ key: string; items: unknown[] }> }>>;
    };
    const [outer, inner] = value.layout['Umbraco.BlockGrid'];
    outer.areas = [{ key: area, items: [inner] }];
    value.layout['Umbraco.BlockGrid'] = [outer];
    const document = await backend.createPage('must area', type, undefined, [{ alias: 'blocks', value }]);
    await openDocument(page, document);
    const entries = page.locator('umb-block-grid-entry');
    await expect(entries).toHaveCount(2);

    await expectRefusedWithoutMark(page, backend, document);

    for (const entry of await entries.all()) {
      await expect(entry).not.toHaveAttribute('settings-invalid');
    }
  });

  /** A page with blocks of one kind that are edited inline; the first `hidden` of them are not exposed. */
  async function createPageWithBlocks(
    backend: Backend,
    purpose: string,
    element: DocumentType,
    blocks: BlockDefinition[],
    hidden = 0,
  ): Promise<Document> {
    const dataType = await backend.createBlockListDataType(purpose, element.id, { inline: true });
    const type = await backend.createDocumentType(purpose, { properties: [{ alias: 'blocks', dataType }] });
    const value = blockListValue(blocks) as { expose: unknown[] };
    value.expose.splice(0, hidden);
    return backend.createPage(purpose, type, undefined, [{ alias: 'blocks', value }]);
  }

  /** The browser and Umbraco's validation find nothing, the publish itself is refused: only a general error shows. */
  async function expectRefusedWithoutMark(
    page: Page,
    backend: Backend,
    document: Document,
    language?: Language,
  ): Promise<void> {
    const publishing = waitForPublish(page, document);
    await clickPublish(page, language);
    const response = await publishing;
    expect(response.status()).toBe(400);
    expect(await response.json()).toMatchObject({ title: 'Invalid document', invalidProperties: ['blocks'] });
    await expect(notification(page, 'The specified document had an invalid configuration.')).toBeVisible();
    expect(await stateOf(backend, document, language)).toBe('Draft');
  }

  test('the server refuses the page and the block by itself', async ({ backend }) => {
    const type = await createButtonType(backend, 'must server');
    const withText = await backend.createPage('must server text', type, undefined, [
      switchedOn,
      { alias: 'buttonText', value: 'Read more' },
    ]);
    const empty = await backend.createPage('must server', type, undefined, [switchedOn]);
    const withBlock = await createBlockPage(backend, 'must server block', { on: ['content'] });

    for (const [document, alias] of [
      [empty, 'buttonText'],
      [withBlock, 'blocks'],
    ] as const) {
      const response = await backend.publishThroughApi(document);
      expect(response.status()).toBe(400);
      expect(await response.json()).toMatchObject({ title: 'Invalid document', invalidProperties: [alias] });
      expect(await stateOf(backend, document)).toBe('Draft');
    }
    expect((await backend.publishThroughApi(withText)).status()).toBe(200);
  });
});

test.describe('in the property settings', () => {
  const ALREADY_MANDATORY = 'Not available: the property is already mandatory.';
  const NOT_FOR_PROPERTY = "Not available for a property with a 'mandatory when' rule.";
  const NOT_FOR_CONTAINER = "Not available: it holds a property with a 'mandatory when' rule.";

  const showRules = (settings: Locator): Promise<void> => settings.getByRole('tab', { name: 'Rules', exact: true }).click();

  async function openPropertyRules(page: Page, name: string): Promise<Locator> {
    const settings = await openPropertySettings(page, name);
    await showRules(settings);
    await expect(mandatoryWhenBox(page)).toBeVisible();
    return settings;
  }

  async function submit(settings: Locator): Promise<void> {
    await settings.getByLabel('Submit').click();
    await expect(settings).toHaveCount(0);
  }

  /** Makes the rule "the toggle is on" in the box. */
  async function chooseToggleIsOn(page: Page): Promise<void> {
    await mandatoryWhenSelect(page, 'trigger').selectOption({ label: 'showButton (showButton)' });
    await expect(mandatoryWhenSelect(page, 'comparison')).toBeEnabled();
    await expect(mandatoryWhenIncomplete(page)).toBeVisible();
    await mandatoryWhenSelect(page, 'comparison').selectOption({ label: 'is on' });
    await expect(mandatoryWhenIncomplete(page)).toHaveCount(0);
    await expect(mandatoryWhenRemove(page)).toBeVisible();
  }

  const chosen = (page: Page, part: 'trigger' | 'comparison'): Locator =>
    mandatoryWhenSelect(page, part).locator('option:checked');

  /** The type of the tests, without the rule. */
  const createTypeWithoutRule = async (backend: Backend, purpose: string, options: DocumentTypeOptions = {}) =>
    backend.createDocumentType(purpose, {
      properties: [{ alias: 'showButton', dataType: await backend.findDataType('True/false') }, 'buttonText'],
      ...options,
    });

  for (const isElement of [false, true]) {
    test(`a rule made in the box of ${isElement ? 'an element type' : 'a document type'} is saved, shows again and can be removed`, async ({
      page,
      backend,
    }) => {
      const type = await createTypeWithoutRule(backend, 'must box', { isElement });
      const [trigger, buttonText] = type.properties;
      await openDocumentType(page, type.id);
      let settings = await openPropertyRules(page, 'buttonText');
      await expect(chosen(page, 'trigger')).toHaveText('None');
      await expect(mandatoryWhenRemove(page)).toHaveCount(0);

      await chooseToggleIsOn(page);
      await submit(settings);
      await saveWithRules(page, type.id);

      expect((await backend.getRules(type.id)).properties).toEqual({ [buttonText]: { mandatoryWhen: [{ trigger, ...ON }] } });

      await openDocumentType(page, type.id);
      settings = await openPropertyRules(page, 'buttonText');
      await expect(chosen(page, 'trigger')).toHaveText('showButton (showButton)');
      await expect(mandatoryWhenSelect(page, 'comparison')).toBeEnabled();
      await expect(chosen(page, 'comparison')).toHaveText('is on');

      await mandatoryWhenRemove(page).click();
      await expect(chosen(page, 'trigger')).toHaveText('None');
      await submit(settings);
      await saveWithRules(page, type.id);

      expect((await backend.getRules(type.id)).properties).toEqual({});
    });
  }

  test('a mandatory property has a text in place of the box, until mandatory is switched off', async ({ page, backend }) => {
    const type = await createTypeWithoutRule(backend, 'must already', {
      properties: [
        { alias: 'showButton', dataType: await backend.findDataType('True/false') },
        { alias: 'buttonText', mandatory: true },
      ],
    });
    const [trigger, buttonText] = type.properties;
    // The server keeps such a rule; it does nothing while the property is mandatory.
    await backend.putMandatoryWhen(type.id, { [buttonText]: { trigger, ...ON } });
    await openDocumentType(page, type.id);
    const settings = await openPropertyRules(page, 'buttonText');
    await expect(mandatoryWhenBox(page).getByTestId('dtr-not-available')).toHaveText(ALREADY_MANDATORY);
    await expect(mandatoryWhenSelect(page, 'trigger')).toHaveCount(0);
    await expect(mandatoryWhenRemove(page)).toHaveCount(0);

    await settings.getByRole('tab', { name: 'Content', exact: true }).click();
    await settings.locator('uui-toggle#mandatory').click();
    await showRules(settings);

    await expect(chosen(page, 'trigger')).toHaveText('showButton (showButton)');
    await expect(mandatoryWhenBox(page).getByTestId('dtr-not-available')).toHaveCount(0);
  });

  test('a property with the rule, and the tab that holds it, cannot be hidden for user groups until the rule is removed', async ({
    page,
    backend,
  }) => {
    const dataType = await backend.findDataType('True/false');
    const type = await createTypeWithoutRule(backend, 'must not hide', {
      containers: [
        { name: 'One', type: 'Tab' },
        { name: 'Two', type: 'Tab' },
      ],
      properties: [
        { alias: 'showButton', dataType, container: 'One' },
        { alias: 'buttonText', container: 'Two' },
      ],
    });
    const editors = (root: Locator): Locator => userGroupOption(root, 'editor').locator('input');
    const [one, two] = ['One', 'Two'].map((name) => containerRow(page, type.containers[name]));
    const expectTabTwoAvailable = async (isAvailable: boolean): Promise<void> => {
      await rulesTab(page).click();
      await expect(editors(one)).toBeEnabled();
      await (isAvailable ? expect(editors(two)).toBeEnabled() : expect(editors(two)).toBeDisabled());
      await expect(two.getByTestId('dtr-not-available')).toHaveText(isAvailable ? [] : [NOT_FOR_CONTAINER]);
      await page.getByRole('tab', { name: 'Design', exact: true }).click();
    };
    const openButtonText = async (): Promise<Locator> => {
      await page.locator('umb-content-type-design-editor').getByRole('tab', { name: 'Two' }).click();
      return openPropertyRules(page, 'buttonText');
    };
    await openDocumentType(page, type.id);
    await expectTabTwoAvailable(true);
    let settings = await openButtonText();
    await expect(editors(hideForGroups(settings))).toBeEnabled();

    // In the same open settings, without a save.
    await chooseToggleIsOn(page);
    await expect(editors(hideForGroups(settings))).toBeDisabled();
    await expect(hideForGroups(settings).getByTestId('dtr-not-available')).toHaveText(NOT_FOR_PROPERTY);
    await expect(editors(readOnlyForGroups(settings))).toBeEnabled();
    await mandatoryWhenRemove(page).click();
    await expect(editors(hideForGroups(settings))).toBeEnabled();
    await chooseToggleIsOn(page);
    await expect(editors(hideForGroups(settings))).toBeDisabled();
    await submit(settings);
    await expectTabTwoAvailable(false);
    await saveWithRules(page, type.id);
    await expectTabTwoAvailable(false);

    settings = await openButtonText();
    await expect(editors(hideForGroups(settings))).toBeDisabled();
    await mandatoryWhenRemove(page).click();
    await expect(editors(hideForGroups(settings))).toBeEnabled();
    await submit(settings);
    await expectTabTwoAvailable(true);
  });
});
