// Hide and read-only per user group, with two users: `restricted.page` is a user in a group of its own, and `page` the
// administrator, who is not in that group. The rules tidy the screen and are not access control, so the tests also check
// that every value that is hidden or read-only stays in the page.
//
// Something that is not there yet looks the same as something that is hidden, so every check of an absence comes after
// something else of the same page or block is visible. `recordProperties` tells whether it was there before that.
import {
  blockListValue,
  containerRow,
  contentProperty,
  displaySwitch,
  documentMarker,
  expect,
  hideForGroups,
  openDocument,
  openDocumentType,
  openPropertySettings,
  protectionSwitch,
  readOnlyForGroups,
  recordedProperties,
  recordProperties,
  rulesTab,
  saveButton,
  saveWithRules,
  startAddingProperty,
  test,
  userGroupOption,
  type Backend,
  type BlockPartDefinition,
  type Document,
  type DocumentType,
  type PropertyValue,
  type UserGroup,
} from './helpers';
import type { Locator, Page } from '@playwright/test';

/** Time for Umbraco to go over the properties once more, for a check that nothing comes back. */
const SETTLE_MS = 1000;
const TIDY_TEXT = 'Hiding tidies the screen. It does not protect the value.';
const NOT_AVAILABLE_TEXT = 'Not available for a mandatory property.';
const NOT_AVAILABLE_CONTAINER_TEXT = 'Not available: it holds a mandatory property.';
const DIGITS_ONLY = '^[0-9]+$';

const contentTab = (root: Page | Locator, name: string): Locator => root.getByTestId(`content-tab:tab/${name.toLowerCase()}`);
const propertyGroup = (root: Page | Locator, name: string): Locator => root.getByTestId(`property-group:${name}`);
const publishButton = (page: Page): Locator => page.getByRole('button', { name: 'Save and publish', exact: true });
/** Umbraco saves a page also when it refuses to publish it. Without waiting for it, the clean-up deletes the page meanwhile. */
const waitForSave = (page: Page) =>
  page.waitForResponse((response) => response.request().method() === 'PUT' && /\/document\/[0-9a-f-]+$/.test(response.url()));
const dialog = (page: Page): Locator => page.locator('umb-workspace-modal');
const inlineBlock = (page: Page): Locator => page.locator('umb-inline-list-block');
const warnings = (root: Page | Locator): Locator => root.getByTestId('dtr-rule-warnings');

async function expectProperties(root: Page | Locator, visible: string[], hidden: string[] = []): Promise<void> {
  for (const alias of visible) {
    await expect(contentProperty(root, alias), `${alias} is there`).toBeVisible();
    await expect(contentProperty(root, alias), `${alias} is there once`).toHaveCount(1);
  }
  for (const alias of hidden) {
    await expect(contentProperty(root, alias), `${alias} is hidden`).toHaveCount(0);
  }
}

test.beforeEach(() => test.slow());
// A click that cannot be done says so, instead of using up the time of the test.
test.use({ actionTimeout: 30_000 });

test.describe('on a page', () => {
  test('a property is hidden for a user in a listed group and visible for another user', async ({ page, backend, restricted }) => {
    const type = await backend.createDocumentType('group hide', { properties: ['first', 'secret', 'last'] });
    await backend.putRules(type.id, { properties: { [type.properties[1]]: { hideForGroups: [restricted.group.alias] } } });
    const document = await backend.createPage('group hide', type);

    await openDocument(restricted.page, document);
    await expectProperties(restricted.page, ['first', 'last'], ['secret']);

    await openDocument(page, document);
    await expectProperties(page, ['first', 'secret', 'last']);
  });

  test('a property is read-only for a user in a listed group and editable for another user', async ({
    page,
    backend,
    restricted,
  }) => {
    const type = await backend.createDocumentType('group read-only', { properties: ['first', 'legal'] });
    await backend.putRules(type.id, { properties: { [type.properties[1]]: { readOnlyForGroups: [restricted.group.alias] } } });
    const document = await backend.createPage('group read-only', type, undefined, [{ alias: 'legal', value: 'Terms' }]);

    await openDocument(restricted.page, document);
    const input = (root: Page, alias: string) => contentProperty(root, alias).locator('input');
    await expect(input(restricted.page, 'legal')).toHaveValue('Terms');
    await expect(input(restricted.page, 'legal')).not.toBeEditable();
    await expect(input(restricted.page, 'first')).toBeEditable();

    await openDocument(page, document);
    await expect(input(page, 'legal')).toHaveValue('Terms');
    await expect(input(page, 'legal')).toBeEditable();
  });

  test('a tab goes with its groups, a group goes alone, and what a composition has in a tab of the same name stays', async ({
    page,
    backend,
    restricted,
  }) => {
    const composition = await backend.createDocumentType('group tab extra', {
      containers: [{ name: 'Shared', type: 'Tab' }],
      properties: [{ alias: 'composed', container: 'Shared' }],
      isElement: true,
    });
    const type = await backend.createDocumentType('group tabs', {
      containers: [
        { name: 'Main', type: 'Tab' },
        { name: 'Basics', type: 'Group', tab: 'Main' },
        { name: 'Internal', type: 'Group', tab: 'Main' },
        { name: 'Technical', type: 'Tab' },
        { name: 'Inner', type: 'Group', tab: 'Technical' },
        { name: 'Shared', type: 'Tab' },
      ],
      properties: [
        { alias: 'title', container: 'Basics' },
        { alias: 'internal', container: 'Internal' },
        { alias: 'technical', container: 'Technical' },
        { alias: 'inner', container: 'Inner' },
        { alias: 'own', container: 'Shared' },
      ],
      compositions: [composition.id],
    });
    const hide = { hideForGroups: [restricted.group.alias] };
    const { Internal, Technical, Shared } = type.containers;
    await backend.putRules(type.id, { containers: { [Internal]: hide, [Technical]: hide, [Shared]: hide } });
    const document = await backend.createPage('group tabs', type);
    const other = await backend.createPage('group tabs other', type);

    await openDocument(restricted.page, document);
    // Also after another page of the type was opened in the same editor, and this one again.
    for (const next of [undefined, other, document]) {
      if (next) {
        await openInTree(restricted.page, next);
      }
      await expectProperties(restricted.page, ['title'], ['internal']);
      await expect(propertyGroup(restricted.page, 'Basics')).toBeVisible();
      await expect(propertyGroup(restricted.page, 'Internal')).toHaveCount(0);
      await expect(contentTab(restricted.page, 'Technical')).toHaveCount(0);
      await contentTab(restricted.page, 'Shared').click();
      await expectProperties(restricted.page, ['composed'], ['own']);
      await contentTab(restricted.page, 'Main').click();
    }

    await openDocument(page, document);
    await expectProperties(page, ['title', 'internal']);
    await contentTab(page, 'Technical').click();
    await expectProperties(page, ['technical', 'inner']);
    await contentTab(page, 'Shared').click();
    await expectProperties(page, ['composed', 'own']);
  });

  // With one tab left Umbraco shows no tabs, only what is in it.
  for (const left of [['Second'], ['Second', 'Third']]) {
    test(`the second tab shows when the first tab is hidden, with ${left.length} left`, async ({ page, backend, restricted }) => {
      const names = ['First', ...left];
      const type = await backend.createDocumentType('group first tab', {
        containers: names.map((name) => ({ name, type: 'Tab' })),
        properties: names.map((name) => ({ alias: `in${name}`, container: name })),
      });
      await backend.putRules(type.id, { containers: { [type.containers.First]: { hideForGroups: [restricted.group.alias] } } });
      const document = await backend.createPage('group first tab', type);

      await openDocument(restricted.page, document);
      await expectProperties(restricted.page, ['inSecond'], ['inFirst']);
      await expect(contentTab(restricted.page, 'First')).toHaveCount(0);
      await expect(contentTab(restricted.page, 'Third')).toHaveCount(left.length - 1);
      // The editor did not end on the text for an address that does not exist.
      await restricted.page.waitForTimeout(SETTLE_MS);
      await expectProperties(restricted.page, ['inSecond'], ['inFirst']);

      await openDocument(page, document);
      await expectProperties(page, ['inFirst']);
      await expect(contentTab(page, 'First')).toBeVisible();
    });
  }

  test('a page of another document type shows its own tabs after a tab was removed', async ({ backend, restricted }) => {
    const create = (purpose: string, last: string) =>
      backend.createDocumentType(purpose, {
        containers: [
          { name: 'First', type: 'Tab' },
          { name: 'Technical', type: 'Tab' },
          { name: last, type: 'Tab' },
        ],
        properties: [
          { alias: `first${last}`, container: 'First' },
          { alias: `technical${last}`, container: 'Technical' },
          { alias: `last${last}`, container: last },
        ],
      });
    const type = await create('group removed tab', 'One');
    const otherType = await create('group own tabs', 'Two');
    await backend.putRules(type.id, { containers: { [type.containers.Technical]: { hideForGroups: [restricted.group.alias] } } });
    const document = await backend.createPage('group removed tab', type);
    const other = await backend.createPage('group own tabs', otherType);
    const expectWithoutTechnical = async (): Promise<void> => {
      await expectProperties(restricted.page, ['firstOne']);
      await expect(contentTab(restricted.page, 'One')).toBeVisible();
      await expect(contentTab(restricted.page, 'Technical')).toHaveCount(0);
    };

    await openDocument(restricted.page, document);
    await expectWithoutTechnical();

    await openInTree(restricted.page, other);
    await expectProperties(restricted.page, ['firstTwo'], ['firstOne']);
    await expect(contentTab(restricted.page, 'One')).toHaveCount(0);
    await contentTab(restricted.page, 'Technical').click();
    await expectProperties(restricted.page, ['technicalTwo']);
    await contentTab(restricted.page, 'Two').click();
    await expectProperties(restricted.page, ['lastTwo']);
    await contentTab(restricted.page, 'First').click();

    await openInTree(restricted.page, document);
    await expectWithoutTechnical();
  });

  /** Opens a page through the tree: Umbraco keeps the editor and its contexts. */
  async function openInTree(page: Page, document: Document): Promise<void> {
    await page.getByRole('link', { name: document.name, exact: true }).click();
    await expect(page.getByLabel('Enter a name...', { exact: true }).first()).toHaveValue(document.name);
  }

  test('values that are hidden or read-only stay when a user who sees less saves and publishes', async ({ backend, restricted }) => {
    const type = await backend.createDocumentType('group values', {
      containers: [{ name: 'Technical', type: 'Tab' }],
      properties: ['title', 'secret', 'legal', { alias: 'technical', container: 'Technical' }],
    });
    const [, secret, legal] = type.properties;
    const groups = [restricted.group.alias];
    await backend.putRules(type.id, {
      properties: { [secret]: { hideForGroups: groups }, [legal]: { readOnlyForGroups: groups } },
      containers: { [type.containers.Technical]: { hideForGroups: groups } },
    });
    const document = await backend.createPage('group values', type, undefined, [
      { alias: 'title', value: 'Before' },
      { alias: 'secret', value: 'Hidden value' },
      { alias: 'legal', value: 'Read-only value' },
      { alias: 'technical', value: 'Value in a hidden tab' },
    ]);

    await openDocument(restricted.page, document);
    await expectProperties(restricted.page, ['title', 'legal'], ['secret', 'technical']);
    await contentProperty(restricted.page, 'title').locator('input').fill('After');
    await publishButton(restricted.page).click();

    await expect.poll(async () => (await backend.getDocument(document)).variants[0].state).toBe('Published');
    const { values } = await backend.getDocument(document);
    expect(Object.fromEntries(values.map(({ alias, value }) => [alias, value]))).toEqual({
      title: 'After',
      secret: 'Hidden value',
      legal: 'Read-only value',
      technical: 'Value in a hidden tab',
    });
  });

  test('what is hidden was never there while the page loads', async ({ backend, restricted }) => {
    const type = await backend.createDocumentType('group flash', {
      containers: [{ name: 'Internal', type: 'Group' }],
      properties: ['first', 'secret', { alias: 'internal', container: 'Internal' }],
    });
    const hide = { hideForGroups: [restricted.group.alias] };
    await backend.putRules(type.id, {
      properties: { [type.properties[1]]: hide },
      containers: { [type.containers.Internal]: hide },
    });
    const document = await backend.createPage('group flash', type);
    await recordProperties(restricted.page);

    await openDocument(restricted.page, document);

    await expectProperties(restricted.page, ['first'], ['secret', 'internal']);
    await expectNeverThere(restricted.page, 'first', ['secret', 'internal']);
  });

  test('a hidden tab with a value that the server refuses gives its message and no uncaught error', async ({
    backend,
    restricted,
  }) => {
    const type = await backend.createDocumentType('group refused', {
      containers: [{ name: 'Technical', type: 'Tab' }],
      properties: ['title', { alias: 'digits', pattern: DIGITS_ONLY, container: 'Technical' }],
    });
    await backend.putRules(type.id, { containers: { [type.containers.Technical]: { hideForGroups: [restricted.group.alias] } } });
    const document = await backend.createPage('group refused', type, undefined, [{ alias: 'digits', value: 'letters' }]);
    // Umbraco's error must have happened, or its absence from the uncaught errors says nothing.
    await restricted.page.addInitScript(() => {
      const rejections: string[] = [];
      Object.assign(window, { dtrE2eRejections: rejections });
      window.addEventListener('unhandledrejection', ({ reason }) => rejections.push(String(reason?.message)));
    });

    await openDocument(restricted.page, document);
    await expectProperties(restricted.page, ['title'], ['digits']);
    const validated = restricted.page.waitForResponse((response) => response.url().includes(`/document/${document.id}/validate`));
    const saved = waitForSave(restricted.page);
    await publishButton(restricted.page).click();

    expect((await validated).status()).toBe(400);
    await expect(restricted.page.locator('uui-toast-notification')).toBeVisible();
    await expect
      .poll(() => restricted.page.evaluate(() => (window as unknown as { dtrE2eRejections: string[] }).dtrE2eRejections))
      .toContainEqual(expect.stringContaining('Could not find the declared container'));
    expect((await saved).status()).toBe(200);
    expect((await backend.getDocument(document)).variants[0].state).toBe('Draft');
  });
});

/** Whether the properties were never put on the page, now that it has settled; `there` proves that the recorder works. */
async function expectNeverThere(page: Page, there: string, aliases: string[]): Promise<void> {
  await page.waitForTimeout(SETTLE_MS);
  const recorded = await recordedProperties(page);
  expect(recorded[there].attached, 'the recorder works').toBeGreaterThan(0);
  for (const alias of aliases) {
    expect(recorded[alias], `${alias} was never there`).toBeUndefined();
  }
}

test.describe('in a block', () => {
  /** An element type with a hidden property, a hidden group and a read-only property. The aliases start with `prefix`. */
  async function createHidingElementType(backend: Backend, prefix: string, group: UserGroup): Promise<DocumentType> {
    const type = await backend.createDocumentType(`group ${prefix}`, {
      containers: [
        { name: 'Shown', type: 'Group' },
        { name: 'Internal', type: 'Group' },
      ],
      properties: [
        { alias: `${prefix}Title`, container: 'Shown' },
        { alias: `${prefix}Secret`, container: 'Shown' },
        { alias: `${prefix}Internal`, container: 'Internal' },
        { alias: `${prefix}Legal`, container: 'Shown' },
      ],
      isElement: true,
    });
    const hide = { hideForGroups: [group.alias] };
    await backend.putRules(type.id, {
      properties: { [type.properties[1]]: hide, [type.properties[3]]: { readOnlyForGroups: [group.alias] } },
      containers: { [type.containers.Internal]: hide },
    });
    return type;
  }

  /** A page with one block that has the hiding types for its content and its settings. */
  async function createBlockPage(backend: Backend, group: UserGroup, inline: boolean): Promise<Document> {
    const content = await createHidingElementType(backend, 'content', group);
    const settings = await createHidingElementType(backend, 'settings', group);
    const dataType = await backend.createBlockListDataType('group blocks', content.id, { inline, settings: settings.id });
    const part = (type: DocumentType, prefix: string): BlockPartDefinition => ({
      contentType: type.id,
      values: ['Title', 'Secret', 'Internal', 'Legal'].map((name) => ({ alias: `${prefix}${name}`, value: `${prefix} ${name}` })),
    });
    return createPageWithBlock(backend, dataType, {
      ...part(content, 'content'),
      settings: part(settings, 'settings'),
    });
  }

  async function createPageWithBlock(
    backend: Backend,
    dataType: string,
    block: BlockPartDefinition & { settings?: BlockPartDefinition },
  ): Promise<Document> {
    const type = await backend.createDocumentType('group block page', { properties: [{ alias: 'blocks', dataType }] });
    return backend.createPage('group block page', type, undefined, [{ alias: 'blocks', value: blockListValue([block]) }]);
  }

  async function openBlock(page: Page, inline: boolean): Promise<Locator> {
    await page.locator(inline ? 'umb-inline-list-block button#open-part' : 'umb-block-list-entry umb-ref-list-block').click();
    return inline ? inlineBlock(page) : dialog(page);
  }

  /** The settings have a tab in the dialog of a block. An inline block opens them in a dialog of their own. */
  async function openSettings(page: Page, block: Locator, inline: boolean): Promise<Locator> {
    if (inline) {
      await page.locator('umb-block-list-entry').hover();
      await page.locator('umb-block-list-entry').getByRole('link', { name: 'Settings', exact: true }).click();
    } else {
      await block.getByRole('tab', { name: 'Settings', exact: true }).click();
    }
    return dialog(page);
  }

  for (const inline of [false, true]) {
    test(`a property and a group are hidden in the content and the settings of a block, ${
      inline ? 'inline' : 'in its dialog'
    }`, async ({ page, backend, restricted }) => {
      const document = await createBlockPage(backend, restricted.group, inline);
      await recordProperties(restricted.page);

      await openDocument(restricted.page, document);
      let block = await openBlock(restricted.page, inline);
      for (const prefix of ['content', 'settings']) {
        if (prefix === 'settings') {
          block = await openSettings(restricted.page, block, inline);
        }
        await expectProperties(block, [`${prefix}Title`], [`${prefix}Secret`, `${prefix}Internal`]);
        await expect(propertyGroup(block, 'Internal')).toHaveCount(0);
        await expectNeverThere(restricted.page, `${prefix}Title`, [`${prefix}Secret`, `${prefix}Internal`]);
        await expectProperties(block, [`${prefix}Title`], [`${prefix}Secret`, `${prefix}Internal`]);
      }

      await openDocument(page, document);
      const other = await openBlock(page, inline);
      await expectProperties(other, ['contentTitle', 'contentSecret', 'contentInternal']);
      await expectProperties(await openSettings(page, other, inline), ['settingsTitle', 'settingsSecret', 'settingsInternal']);
    });
  }

  for (const inline of [false, true]) {
    test(`a read-only property in a block cannot be changed, and hidden and read-only values stay after a save, ${
      inline ? 'inline' : 'in its dialog'
    }`, async ({ page, backend, restricted }) => {
      const document = await createBlockPage(backend, restricted.group, inline);
      const input = (root: Locator, alias: string) => contentProperty(root, alias).locator('input');

      await openDocument(restricted.page, document);
      let block = await openBlock(restricted.page, inline);
      for (const prefix of ['content', 'settings']) {
        if (prefix === 'settings') {
          block = await openSettings(restricted.page, block, inline);
        }
        await expectProperties(block, [`${prefix}Title`, `${prefix}Legal`], [`${prefix}Secret`, `${prefix}Internal`]);
        await expect(input(block, `${prefix}Legal`)).toHaveValue(`${prefix} Legal`);
        await expect(input(block, `${prefix}Legal`)).not.toBeEditable();
        await input(block, `${prefix}Title`).fill(`${prefix} changed`);
      }
      await dialog(restricted.page).getByTestId('workspace-action:Umb.WorkspaceAction.Block.SubmitUpdate').click();
      await expect(dialog(restricted.page)).toHaveCount(0);
      const saved = waitForSave(restricted.page);
      await saveButton(restricted.page).click();
      expect((await saved).status()).toBe(200);

      const { contentData, settingsData } = (await backend.getDocument(document)).values[0].value as Record<
        'contentData' | 'settingsData',
        Array<{ values: PropertyValue[] }>
      >;
      const stored = [...contentData, ...settingsData].flatMap(({ values }) => values).map(({ alias, value }) => [alias, value]);
      expect(Object.fromEntries(stored)).toEqual({
        contentTitle: 'content changed',
        contentSecret: 'content Secret',
        contentInternal: 'content Internal',
        contentLegal: 'content Legal',
        settingsTitle: 'settings changed',
        settingsSecret: 'settings Secret',
        settingsInternal: 'settings Internal',
        settingsLegal: 'settings Legal',
      });

      await openDocument(page, document);
      const other = await openBlock(page, inline);
      await expect(input(other, 'contentLegal')).toBeEditable();
      await expect(input(await openSettings(page, other, inline), 'settingsLegal')).toBeEditable();
    });
  }

  test('the message of the browser about a value goes when its property becomes hidden in a block', async ({ page, backend }) => {
    const { type, value } = await createLimitedType(backend, true);
    const dataType = await backend.createBlockListDataType('group limited', type.id, { inline: true });
    const document = await createPageWithBlock(backend, dataType, { contentType: type.id, values: [value] });
    await openDocument(page, document);
    const block = await openBlock(page, true);

    await expectMessageGoesWithProperty(page, block, 'content');
  });
});

test('the message of the browser about a value goes when its property becomes hidden on a page', async ({ page, backend }) => {
  const { type, value } = await createLimitedType(backend, false);
  const document = await backend.createPage('group limited', type, undefined, [value]);
  await openDocument(page, document);

  await expectMessageGoesWithProperty(page, page, 'document');
});

/**
 * A type with a text of at most five characters and a value that is too long. Not a validation pattern: Umbraco leaves
 * that to the server, and only the messages of the browser go with a property.
 */
async function createLimitedType(backend: Backend, isElement: boolean): Promise<{ type: DocumentType; value: PropertyValue }> {
  const dataType = await backend.createTextDataType('group limited', 5);
  const type = await backend.createDocumentType('group limited', {
    properties: ['title', { alias: 'short', dataType }],
    isElement,
  });
  return { type, value: { alias: 'short', value: 'much too long' } };
}

/** Makes Umbraco validate, then hides the property `short` with the probe of the test site and shows it again. */
async function expectMessageGoesWithProperty(page: Page, root: Page | Locator, part: string): Promise<void> {
  // The server refuses the value too, and what it says stays: without its answer only the message of the browser is left.
  await page.route('**/validate**', (route) => route.fulfill({ status: 200 }));
  const short = contentProperty(root, 'short');
  const message = short.locator('umb-form-validation-message #messages');
  await expect(short).toBeVisible();
  const saved = waitForSave(page);
  await publishButton(page).click();
  await expect(message).toContainText('too many');
  expect((await saved).status()).toBe(200);
  expect(await clientMessages(root)).toHaveLength(1);

  const hide = async (denied: boolean): Promise<void> => {
    const applied = await page.evaluate(
      (detail) => {
        document.dispatchEvent(new CustomEvent('dtr-e2e-block-guard', { detail }));
        return detail.applied;
      },
      { part, alias: 'short', denied, through: 'applier', applied: 0 },
    );
    expect(applied, 'where the rule was applied').toBeGreaterThan(0);
  };
  await hide(true);
  await expectProperties(root, ['title'], ['short']);
  await page.waitForTimeout(SETTLE_MS);
  expect(await clientMessages(root)).toEqual([]);

  await hide(false);
  await expect(short).toBeVisible();
  await page.waitForTimeout(SETTLE_MS);
  await expect(message).toBeEmpty();
}

/** The messages of the browser about `short` that Umbraco holds, also when nothing shows them. */
async function clientMessages(root: Page | Locator): Promise<string[]> {
  return contentProperty(root, 'title').evaluate(async (property) => {
    const module = '@umbraco-cms/backoffice/validation';
    const { UMB_VALIDATION_CONTEXT } = await import(module);
    const context = await (property as unknown as { getContext(token: unknown): Promise<any> }).getContext(UMB_VALIDATION_CONTEXT);
    return context.messages
      .getNotFilteredMessages()
      .filter((message: { type: string; path: string }) => message.type === 'client' && message.path.includes("'short'"))
      .map((message: { body: string }) => message.body);
  });
}

test.describe('in the document type editor', () => {
  /** Opens the settings of a property and their Rules tab. Returns the dialog. */
  async function openPropertyRules(page: Page, name: string): Promise<Locator> {
    const settings = await openPropertySettings(page, name);
    await settings.getByRole('tab', { name: 'Rules', exact: true }).click();
    await expect(hideForGroups(settings)).toBeVisible();
    return settings;
  }

  async function submit(settings: Locator): Promise<void> {
    await settings.getByLabel('Submit').click();
    await expect(settings).toHaveCount(0);
  }

  /** Switches a user group on or off in a picker. */
  async function pick(row: Locator, alias: string, on = true): Promise<void> {
    await userGroupOption(row, alias).click();
    if (on) {
      await expect(userGroupOption(row, alias).locator('input')).toBeChecked();
    }
  }

  const openDesign = (page: Page): Promise<void> => page.getByRole('tab', { name: 'Design', exact: true }).click();

  test('groups that are picked for a property and a tab are stored and shown again', async ({ page, backend }) => {
    const group = await backend.createUserGroup('picked');
    const type = await backend.createDocumentType('group pick', {
      containers: [{ name: 'Technical', type: 'Tab' }],
      properties: ['title', { alias: 'technical', container: 'Technical' }],
    });
    const tab = type.containers.Technical;
    await openDocumentType(page, type.id);
    await rulesTab(page).click();
    const row = containerRow(page, tab);
    await expect(row).toContainText('Hide for user groups');
    await expect(page.locator('doc-type-rules-containers-editor')).toContainText(TIDY_TEXT);
    await pick(row, group.alias);
    await openDesign(page);
    const settings = await openPropertyRules(page, 'title');
    await expect(hideForGroups(settings)).toContainText(TIDY_TEXT);
    await pick(hideForGroups(settings), group.alias);
    await pick(readOnlyForGroups(settings), group.alias);
    await submit(settings);

    await saveWithRules(page, type.id);

    expect(await backend.getRules(type.id)).toMatchObject({
      properties: { [type.properties[0]]: { hideForGroups: [group.alias], readOnlyForGroups: [group.alias] } },
      containers: { [tab]: { hideForGroups: [group.alias] } },
    });
    await openDocumentType(page, type.id);
    const again = await openPropertyRules(page, 'title');
    await expect(userGroupOption(hideForGroups(again), group.alias).locator('input')).toBeChecked();
    await expect(userGroupOption(readOnlyForGroups(again), group.alias).locator('input')).toBeChecked();
    await expect(userGroupOption(hideForGroups(again), 'admin').locator('input')).not.toBeChecked();
    await submit(again);
    await rulesTab(page).click();
    await expect(userGroupOption(row, group.alias).locator('input')).toBeChecked();
    await expect(userGroupOption(containerRow(page, type.group!), group.alias).locator('input')).not.toBeChecked();
  });

  type Setter = 'setProperty' | 'setContainer';

  /**
   * Stores rules from outside a control, as when another control does it. With `click` it also clicks that checkbox
   * before the control can render again, and gives whether `shown` was checked at that moment.
   */
  async function storeOutside(
    control: Locator,
    setter: Setter,
    args: unknown[],
    then?: { shown: Locator; click: Locator },
  ): Promise<boolean | undefined> {
    const shown = await then?.shown.elementHandle();
    const click = await then?.click.elementHandle();
    return control.evaluate(
      async (element, { setter, args, shown, click }) => {
        type Host = { getContext(alias: string, options: object): Promise<Record<string, (...args: unknown[]) => void>> };
        const context = await (element as unknown as Host).getContext('DocTypeRules.WorkspaceContext', {
          passContextAliasMatches: true,
        });
        context[setter](...args);
        // No await from here to the click: rendering waits for this function.
        const checked = (shown as HTMLInputElement | undefined)?.checked;
        (click as HTMLInputElement | undefined)?.click();
        return checked;
      },
      { setter, args, shown, click },
    );
  }

  const optionInput = (row: Locator, alias: string): Locator => userGroupOption(row, alias).locator('input');
  const newer = { hideForGroups: ['editor', 'writer'] };

  async function createHiddenForEditors(backend: Backend, name: string): Promise<DocumentType> {
    const type = await backend.createDocumentType(name, { properties: ['title'] });
    await backend.putRules(type.id, {
      properties: { [type.properties[0]]: { hideForGroups: ['editor'] } },
      containers: { [type.group!]: { hideForGroups: ['editor'] } },
    });
    return type;
  }

  test('a picker follows what is stored outside it, and a click keeps that', async ({ page, backend }) => {
    const type = await createHiddenForEditors(backend, 'group follow');
    await openDocumentType(page, type.id);
    const settings = await openPropertyRules(page, 'title');
    await expect(optionInput(hideForGroups(settings), 'editor')).toBeChecked();
    await expect(optionInput(hideForGroups(settings), 'writer')).not.toBeChecked();
    await storeOutside(settings.locator('doc-type-rules-property-groups-editor'), 'setProperty', [type.properties[0], 'title', newer]);
    // The rules context tells the control that something changed.
    await expect(optionInput(hideForGroups(settings), 'writer')).toBeChecked();
    await pick(hideForGroups(settings), 'translator');
    await expect(optionInput(hideForGroups(settings), 'writer')).toBeChecked();
    await submit(settings);
    await rulesTab(page).click();
    const row = containerRow(page, type.group!);
    await expect(optionInput(row, 'editor')).toBeChecked();
    await expect(optionInput(row, 'writer')).not.toBeChecked();
    await storeOutside(page.locator('doc-type-rules-containers-editor'), 'setContainer', [type.group, newer]);
    await expect(optionInput(row, 'writer')).toBeChecked();
    await pick(row, 'editor', false);
    await expect(optionInput(row, 'writer')).toBeChecked();

    await saveWithRules(page, type.id);

    expect(await backend.getRules(type.id)).toMatchObject({
      properties: { [type.properties[0]]: { hideForGroups: ['editor', 'writer', 'translator'] } },
      containers: { [type.group!]: { hideForGroups: ['writer'] } },
    });
  });

  test('a click in a picker that still shows an old selection keeps what was stored since', async ({ page, backend }) => {
    const type = await createHiddenForEditors(backend, 'group stale');
    await openDocumentType(page, type.id);
    const settings = await openPropertyRules(page, 'title');
    const property = hideForGroups(settings);
    await expect(optionInput(property, 'editor')).toBeChecked();
    const writerInProperty = await storeOutside(
      settings.locator('doc-type-rules-property-groups-editor'),
      'setProperty',
      [type.properties[0], 'title', newer],
      { shown: optionInput(property, 'writer'), click: optionInput(property, 'translator') },
    );
    expect(writerInProperty, 'the picker showed the old selection when it was clicked').toBe(false);
    await expect(optionInput(property, 'writer')).toBeChecked();
    await expect(optionInput(property, 'translator')).toBeChecked();
    await submit(settings);
    await rulesTab(page).click();
    const row = containerRow(page, type.group!);
    await expect(optionInput(row, 'editor')).toBeChecked();
    const writerInContainer = await storeOutside(
      page.locator('doc-type-rules-containers-editor'),
      'setContainer',
      [type.group, newer],
      { shown: optionInput(row, 'writer'), click: optionInput(row, 'editor') },
    );
    expect(writerInContainer, 'the picker showed the old selection when it was clicked').toBe(false);
    await expect(optionInput(row, 'writer')).toBeChecked();
    await expect(optionInput(row, 'editor')).not.toBeChecked();

    await saveWithRules(page, type.id);

    expect(await backend.getRules(type.id)).toMatchObject({
      properties: { [type.properties[0]]: { hideForGroups: ['editor', 'writer', 'translator'] } },
      containers: { [type.group!]: { hideForGroups: ['writer'] } },
    });
  });

  test('the hide picker follows the mandatory switch', async ({ page, backend }) => {
    const type = await backend.createDocumentType('group mandatory', { properties: ['title'] });
    await openDocumentType(page, type.id);
    const settings = await openPropertyRules(page, 'title');
    await expect(userGroupOption(hideForGroups(settings), 'editor').locator('input')).toBeEnabled();

    await settings.getByRole('tab', { name: 'Content', exact: true }).click();
    await settings.locator('uui-toggle#mandatory').click();
    await settings.getByRole('tab', { name: 'Rules', exact: true }).click();

    await expect(userGroupOption(hideForGroups(settings), 'editor').locator('input')).toBeDisabled();
    await expect(hideForGroups(settings).getByTestId('dtr-not-available')).toHaveText(NOT_AVAILABLE_TEXT);
    await expect(userGroupOption(readOnlyForGroups(settings), 'editor').locator('input')).toBeEnabled();
  });

  test('a tab or group that holds a mandatory property cannot be hidden', async ({ page, backend }) => {
    const type = await backend.createDocumentType('group holds mandatory', {
      containers: [
        { name: 'Main', type: 'Tab' },
        { name: 'Required', type: 'Group', tab: 'Main' },
        { name: 'Optional', type: 'Group', tab: 'Main' },
      ],
      properties: [
        { alias: 'title', container: 'Required', mandatory: true },
        { alias: 'intro', container: 'Optional' },
      ],
    });
    await openDocumentType(page, type.id);

    await rulesTab(page).click();

    for (const name of ['Main', 'Required']) {
      const row = containerRow(page, type.containers[name]);
      await expect(userGroupOption(row, 'editor').locator('input')).toBeDisabled();
      await expect(row.getByTestId('dtr-not-available')).toHaveText(NOT_AVAILABLE_CONTAINER_TEXT);
    }
    const optional = containerRow(page, type.containers.Optional);
    await expect(userGroupOption(optional, 'editor').locator('input')).toBeEnabled();
    await expect(optional.getByTestId('dtr-not-available')).toHaveCount(0);
  });

  test('a stored hide rule on a mandatory property shows a warning', async ({ page, backend }) => {
    const type = await backend.createDocumentType('group ignored', { properties: [{ alias: 'title', mandatory: true }] });
    await backend.putRules(type.id, { properties: { [type.properties[0]]: { hideForGroups: ['editor'] } } });
    await openDocumentType(page, type.id);

    const settings = await openPropertyRules(page, 'title');

    await expect(warnings(settings).locator('li')).toHaveText(['This rule is ignored: the property is mandatory.']);
    await expect(warnings(settings).locator('uui-icon svg')).toBeVisible();
    await expect(warnings(settings)).toHaveCSS('border-left-style', 'solid');
  });

  test('a user group that does not exist can be seen and removed', async ({ page, backend }) => {
    const type = await backend.createDocumentType('group unknown', { properties: ['title'] });
    await backend.putRules(type.id, {
      properties: { [type.properties[0]]: { hideForGroups: ['dtrGone'] } },
      containers: { [type.group!]: { hideForGroups: ['dtrGone'] } },
    });
    const warning = 'The user group "dtrGone" does not exist.';
    await openDocumentType(page, type.id);
    let settings = await openPropertyRules(page, 'title');
    await expect(hideForGroups(settings).getByTestId('dtr-user-group:dtrGone')).toContainText('dtrGone (unknown)');
    await expect(warnings(settings).locator('li')).toHaveText([warning]);
    await pick(hideForGroups(settings), 'dtrGone', false);
    await submit(settings);
    await rulesTab(page).click();
    await expect(warnings(page).locator('li')).toHaveText([warning]);
    await expect(warnings(page).locator('uui-icon svg')).toBeVisible();
    await expect(warnings(page)).toHaveCSS('border-left-style', 'solid');
    await pick(containerRow(page, type.group!), 'dtrGone', false);

    await saveWithRules(page, type.id);

    await expect(warnings(page)).toHaveCount(0);
    await expect(containerRow(page, type.group!).getByTestId('dtr-user-group:dtrGone')).toHaveCount(0);
    await openDesign(page);
    settings = await openPropertyRules(page, 'title');
    await expect(userGroupOption(hideForGroups(settings), 'editor')).toBeVisible();
    await expect(hideForGroups(settings).getByTestId('dtr-user-group:dtrGone')).toHaveCount(0);
    await expect(warnings(settings)).toHaveCount(0);
    expect(await backend.getRules(type.id)).toMatchObject({ properties: {}, containers: {} });
  });

  test('a rule on a tab that is not saved yet follows the tab', async ({ page, backend, restricted }) => {
    const type = await backend.createDocumentType('group new tab', {
      // Umbraco moves groups without a tab into the first tab that is added, and shows no tabs when there is only one.
      containers: [{ name: 'Main', type: 'Tab' }],
      properties: [{ alias: 'title', container: 'Main' }],
    });
    await openDocumentType(page, type.id);
    await page.getByTestId('add-tab-button').click();
    const name = page.getByTestId('tab:name-input').locator('input');
    // Until the new tab is the active one, this is the name of the other tab.
    await expect(name).toHaveValue('');
    await name.fill('Fresh');
    await name.press('Tab');
    // The tab needs a property: Umbraco does not store an empty one. Until the new tab is shown, it goes in the other tab.
    await expect(page.locator('umb-content-type-design-editor-property')).toHaveCount(0);
    const property = await startAddingProperty(page, 'freshText');
    await submit(property);
    await rulesTab(page).click();
    const row = page.locator('doc-type-rules-containers-editor umb-property-layout[label="Fresh"]');
    await pick(row, restricted.group.alias);

    await saveWithRules(page, type.id);

    const tab = (await backend.getDocumentType(type.id)).containers.find((container) => container.name === 'Fresh');
    expect(tab, 'the tab was saved').toBeDefined();
    expect((await backend.getRules(type.id)).containers).toEqual({ [tab!.id]: { hideForGroups: [restricted.group.alias] } });

    const document = await backend.createPage('group new tab', type);
    await openDocument(page, document);
    await expect(contentTab(page, 'Fresh')).toBeVisible();
    await openDocument(restricted.page, document);
    await expectProperties(restricted.page, ['title']);
    await expect(contentTab(restricted.page, 'Fresh')).toHaveCount(0);
  });

  test('an element type has only its tabs and groups on the Rules tab', async ({ page, backend }) => {
    const type = await backend.createDocumentType('group element', { properties: ['title'], isElement: true });
    await openDocumentType(page, type.id);

    await rulesTab(page).click();

    await expect(page.locator('doc-type-rules-containers-editor uui-box')).toHaveAttribute('headline', 'Tabs and groups');
    await expect(userGroupOption(containerRow(page, type.group!), 'editor')).toBeVisible();
    await page.waitForTimeout(SETTLE_MS);
    await expect(protectionSwitch(page, 'unpublish')).toHaveCount(0);
    await expect(displaySwitch(page, 'preview')).toHaveCount(0);
    await expect(documentMarker(page)).toHaveCount(0);
  });

  test('a user with only the Settings section can pick user groups', async ({ backend, logInAs }) => {
    const group = await backend.createUserGroup('settings only', ['Umb.Section.Settings']);
    const type = await backend.createDocumentType('group settings only', { properties: ['title'] });
    const page = await logInAs(group);
    await openDocumentType(page, type.id);

    const settings = await openPropertyRules(page, 'title');

    await expect(userGroupOption(hideForGroups(settings), 'admin')).toBeVisible();
    await pick(hideForGroups(settings), group.alias);
    await submit(settings);
    await saveWithRules(page, type.id, () => saveButton(page).click());
    expect((await backend.getRules(type.id)).properties).toEqual({ [type.properties[0]]: { hideForGroups: [group.alias] } });
  });
});
