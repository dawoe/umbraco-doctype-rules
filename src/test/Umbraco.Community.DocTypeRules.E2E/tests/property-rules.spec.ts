// What rules on properties need, in a real backoffice: hiding on pages and in blocks through the package's contexts and
// applier, properties that wait for the rules, warnings and the text for a mandatory property in the Rules views, and
// the Rules tab of element types. They do not depend on a rule of the package: `hide-probe.js` of the test site hides the
// properties whose rules have the member `e2eHide`. `group-rules.spec.ts` covers the rules per user group.
//
// Something that is not there yet looks the same as something that is hidden, so every check of an absence comes after
// another property of the same page or block is visible. `recordProperties` tells whether it was there before that.
import {
  blockListValue,
  contentProperty,
  documentMarker,
  expect,
  nameInput,
  openDocument,
  openDocumentType,
  openPropertySettings,
  openRulesTab,
  propertyMarker,
  protectionSwitch,
  recordedProperties,
  recordProperties,
  richTextValue,
  rulesTab,
  saveButton,
  saveWithRules,
  singleBlockValue,
  test,
  treeItemLink,
  waitForEffectiveRules,
  type Backend,
  type Document,
  type DocumentType,
  type DocumentTypeOptions,
  type Language,
} from './helpers';
import type { Locator, Page, Request, Route } from '@playwright/test';

const EFFECTIVE = '**/umbraco/doctyperules/api/v1/effective**';
const HIDE = { e2eHide: true };
/** The limit of the package for a structure that does not load, `BLOCK_STRUCTURE_WAIT_LIMIT_MS`, and time for the rest. */
const FAILED_STRUCTURE_MS = 10_000 + 5_000;
/** Time for Umbraco to go over the properties once more, for a check that nothing comes back. */
const SETTLE_MS = 1000;

/** A document type whose property `secret` is hidden, between `first` and `last`. */
async function createHidingType(backend: Backend, purpose: string): Promise<DocumentType> {
  const type = await backend.createDocumentType(purpose, { properties: ['first', 'secret', 'last'] });
  await backend.putRules(type.id, { properties: { [type.properties[1]]: HIDE } });
  return type;
}

async function expectProperties(root: Page | Locator, visible: string[], hidden: string[] = []): Promise<void> {
  for (const alias of visible) {
    await expect(contentProperty(root, alias), `${alias} is there`).toBeVisible();
    await expect(contentProperty(root, alias), `${alias} is there once`).toHaveCount(1);
  }
  for (const alias of hidden) {
    await expect(contentProperty(root, alias), `${alias} is hidden`).toHaveCount(0);
  }
}

/** Lets the rules arrive after everything else, so that a property that does not wait for them is seen. */
async function delayRules(page: Page): Promise<void> {
  await page.route(EFFECTIVE, async (route) => {
    await new Promise((resolve) => setTimeout(resolve, 1500));
    await route.fallback();
  });
}

/** Opens a page through the tree: Umbraco keeps the editor and its contexts. */
async function openInTree(page: Page, document: Document): Promise<void> {
  await treeItemLink(page, document.name).click();
  await expect(nameInput(page)).toHaveValue(document.name);
}

test.describe('on a page', () => {
  test('a hidden property is not there on first load', async ({ page, backend }) => {
    const type = await createHidingType(backend, 'hide page');
    const document = await backend.createPage('hide page', type);
    await recordProperties(page);
    await delayRules(page);

    await openDocument(page, document);

    await expectProperties(page, ['first', 'last'], ['secret']);
    await page.waitForTimeout(SETTLE_MS);
    const recorded = await recordedProperties(page);
    expect(recorded.first.attached, 'the recorder works').toBe(1);
    expect(recorded.secret, 'secret was never there').toBeUndefined();
  });

  test('a hidden property stays hidden after opening another page of the type and coming back', async ({ page, backend }) => {
    const type = await createHidingType(backend, 'hide walk');
    const one = await backend.createPage('hide walk one', type);
    const two = await backend.createPage('hide walk two', type);
    await recordProperties(page);
    await openDocument(page, one);
    await expectProperties(page, ['first', 'last'], ['secret']);

    for (const document of [two, one]) {
      await openInTree(page, document);
      await expectProperties(page, ['first', 'last'], ['secret']);
    }

    await page.waitForTimeout(SETTLE_MS);
    expect((await recordedProperties(page)).secret, 'secret was never there').toBeUndefined();
  });

  test('a page of another type shows all its properties', async ({ page, backend }) => {
    const type = await createHidingType(backend, 'hide one type');
    // The same aliases: the rules are for the properties of the other type.
    const otherType = await backend.createDocumentType('show other type', { properties: ['first', 'secret', 'last'] });
    const document = await backend.createPage('hide one type', type);
    const other = await backend.createPage('show other type', otherType);
    await openDocument(page, document);
    await expectProperties(page, ['first', 'last'], ['secret']);

    await openInTree(page, other);
    await expectProperties(page, ['first', 'secret', 'last']);

    await openInTree(page, document);
    await expectProperties(page, ['first', 'last'], ['secret']);
  });

  test('a mandatory property is not hidden', async ({ page, backend }) => {
    const type = await backend.createDocumentType('hide mandatory', {
      properties: ['first', { alias: 'needed', mandatory: true }, 'secret'],
    });
    const [, needed, secret] = type.properties;
    await backend.putRules(type.id, { properties: { [needed]: HIDE, [secret]: HIDE } });
    const document = await backend.createPage('hide mandatory', type);

    await openDocument(page, document);

    // The other one is gone, so the rules were applied.
    await expectProperties(page, ['first', 'needed'], ['secret']);
  });
});

test.describe('while the rules load', () => {
  /** Keeps the requests for the effective rules, of one document type or of all, waiting until `release`. */
  async function holdRules(page: Page, documentType?: string): Promise<{ started: Promise<Request>; release: () => void }> {
    let release = (): void => {};
    const released = new Promise<void>((resolve) => (release = resolve));
    const isHeld = (url: string) => url.includes('/doctyperules/api/v1/effective') && url.includes(documentType ?? '');
    const started = page.waitForRequest((request) => isHeld(request.url()));
    await page.route(EFFECTIVE, async (route) => {
      if (isHeld(route.request().url())) {
        await released;
      }
      await route.fallback();
    });
    return { started, release };
  }

  test('properties appear after 3 seconds when the rules do not arrive', async ({ page, backend }) => {
    const type = await createHidingType(backend, 'rules late');
    const document = await backend.createPage('rules late', type);
    const { started, release } = await holdRules(page);

    const opened = openDocument(page, document);
    await started;
    const start = Date.now();
    await opened;
    // The editor has the properties and keeps them away.
    await expect(page.locator('umb-content-workspace-property')).toHaveCount(3);
    await page.waitForTimeout(start + 1500 - Date.now());
    const early = await contentProperty(page, 'first').or(contentProperty(page, 'secret')).or(contentProperty(page, 'last')).count();
    const checkedAfter = Date.now() - start;
    expect(checkedAfter, 'checked before the limit').toBeLessThan(2900);
    expect(early, 'no property is there at 1.5 seconds').toBe(0);

    await expect(async () => {
      await expectVisibleNow(page, ['first', 'secret', 'last']);
    }).toPass({ timeout: start + 5000 - Date.now(), intervals: [100] });

    release();
    await expectProperties(page, ['first', 'last'], ['secret']);
  });

  test('properties appear at once when loading the rules fails', async ({ page, backend }) => {
    const type = await createHidingType(backend, 'rules fail');
    const document = await backend.createPage('rules fail', type);
    let answered = 0;
    await page.route(EFFECTIVE, async (route) => {
      await route.fulfill({ status: 500, contentType: 'application/problem+json', body: '{"status":500}' });
      answered ||= Date.now();
    });

    const failed = waitForEffectiveRules(page);
    const opened = page.goto(`/umbraco/section/content/workspace/document/edit/${document.id}`);
    expect((await failed).status()).toBe(500);

    await expect(async () => {
      await expectVisibleNow(page, ['first', 'secret', 'last']);
    }).toPass({ timeout: 2000, intervals: [100] });
    expect(Date.now() - answered, 'within 2 seconds of the answer').toBeLessThan(2000);
    await opened;
  });

  test('opening another page while the rules load leaves nothing hidden that should show', async ({ page, backend }) => {
    const type = await createHidingType(backend, 'rules left');
    const otherType = await backend.createDocumentType('rules other', { properties: ['first', 'secret', 'last'] });
    const document = await backend.createPage('rules left', type);
    const other = await backend.createPage('rules other', otherType);
    const { started, release } = await holdRules(page, type.id);
    await openDocument(page, document);
    await started;

    await openInTree(page, other);
    await expectProperties(page, ['first', 'secret', 'last']);

    const arrived = waitForEffectiveRules(page);
    release();
    await arrived;
    await page.waitForTimeout(SETTLE_MS);
    await expectProperties(page, ['first', 'secret', 'last']);

    await openInTree(page, document);
    await expectProperties(page, ['first', 'last'], ['secret']);
  });

  async function expectVisibleNow(page: Page, aliases: string[]): Promise<void> {
    for (const alias of aliases) {
      expect(await contentProperty(page, alias).isVisible(), `${alias} is there`).toBe(true);
    }
  }
});

test.describe('in the document type editor', () => {
  const warnings = (page: Page): Locator => page.getByTestId('dtr-rule-warnings');

  test('warnings show and are replaced after a save', async ({ page, backend }) => {
    const type = await backend.createDocumentType('warnings', { properties: ['title'] });
    const [propertyKey] = type.properties;
    const answers: Record<string, object[]> = {
      GET: [
        { code: 'e2e', message: 'E2E warning about the property', propertyKey },
        { code: 'e2e', message: 'E2E warning about the group', containerKey: type.group },
      ],
      PUT: [{ code: 'e2e', message: 'E2E warning after the save', propertyKey }],
    };
    await page.route(`**/umbraco/doctyperules/api/v1/document-type/${type.id}`, async (route: Route) => {
      const response = await route.fetch();
      const body = await response.json();
      await route.fulfill({ response, json: { ...body, warnings: answers[route.request().method()] } });
    });

    await openDocumentType(page, type.id);
    await openRulesTab(page);
    await expect(warnings(page).locator('li')).toHaveText(['E2E warning about the group']);

    await page.getByRole('tab', { name: 'Design', exact: true }).click();
    let settings = await openPropertySettings(page, 'title');
    await settings.getByRole('tab', { name: 'Rules' }).click();
    await expect(warnings(page).locator('li')).toHaveText(['E2E warning about the property']);
    await propertyMarker(page).fill('changed');
    await settings.getByLabel('Submit').click();
    await expect(settings).toHaveCount(0);

    await saveWithRules(page, type.id);

    settings = await openPropertySettings(page, 'title');
    await settings.getByRole('tab', { name: 'Rules' }).click();
    await expect(warnings(page).locator('li')).toHaveText(['E2E warning after the save']);
    await settings.getByLabel('Submit').click();
    await expect(settings).toHaveCount(0);
    await openRulesTab(page);
    await expect(warnings(page)).toHaveCount(0);

    // Only the document type is saved: no rules are sent, and the warnings are requested again.
    answers.GET = [{ code: 'e2e', message: 'E2E warning after a save without a rule change', containerKey: type.group }];
    const requests: string[] = [];
    page.on('request', (request) => {
      if (request.url().includes('/doctyperules/api/v1/document-type/')) {
        requests.push(request.method());
      }
    });
    await saveButton(page).click();
    await expect(warnings(page).locator('li')).toHaveText(['E2E warning after a save without a rule change']);
    expect(requests).toEqual(['GET']);
  });

  test('the text for a mandatory property shows', async ({ page, backend }) => {
    const type = await backend.createDocumentType('not available', { properties: [{ alias: 'title', mandatory: true }] });
    await openDocumentType(page, type.id);

    const settings = await openPropertySettings(page, 'title');
    await settings.getByRole('tab', { name: 'Rules' }).click();

    // In the control of the test site: the package's own hide picker shows it too.
    await expect(settings.locator('dtr-e2e-property-marker').getByTestId('dtr-not-available')).toHaveText(
      'Not available for a mandatory property.',
    );
  });

  /** Opens an element type and waits until the package has seen it. */
  async function openElementType(page: Page, backend: Backend): Promise<DocumentType> {
    const type = await backend.createDocumentType('element tab', { properties: ['title'], isElement: true });
    const rules = page.waitForResponse((response) => response.url().includes(`/doctyperules/api/v1/document-type/${type.id}`));
    await openDocumentType(page, type.id);
    await rules;
    await expect(page.getByTestId('workspace:view-link:Umb.WorkspaceView.DocumentType.Settings')).toBeVisible();
    return type;
  }

  test('an element type has a Rules tab with its tabs and groups and no document controls', async ({ page, backend }) => {
    const type = await openElementType(page, backend);

    await rulesTab(page).click();
    await expect(page.getByTestId(`dtr-container:${type.group}`)).toBeVisible();
    await page.waitForTimeout(SETTLE_MS);
    await expect(protectionSwitch(page, 'unpublish')).toHaveCount(0);
    await expect(documentMarker(page)).toHaveCount(0);
  });

  test('an element type has a Rules tab that shows only the controls for element types when one is registered', async ({
    page,
    backend,
  }) => {
    const control = page.getByTestId('dtr-e2e-element-type-control');
    await page.addInitScript(() => Object.assign(window, { dtrE2eElementTypeControl: true }));
    await openElementType(page, backend);

    await rulesTab(page).click();
    await expect(control).toBeVisible();
    await page.waitForTimeout(SETTLE_MS);
    await expect(documentMarker(page)).toHaveCount(0);

    // A document type has the other controls too.
    const documentType = await backend.createDocumentType('document tab');
    await openDocumentType(page, documentType.id);
    await openRulesTab(page);
    await expect(control).toBeVisible();
  });
});

test.describe('in a block', () => {
  /** Longer than the default: the block, its page and up to four types are created and removed. */
  test.beforeEach(() => test.slow());

  /** An element type with `title`, `secret` and `teaser`, and `extra` from a composition; `secret` is hidden. */
  async function createHidingElementType(
    backend: Backend,
    { variesByCulture = false }: DocumentTypeOptions = {},
  ): Promise<{ block: DocumentType; composition: DocumentType }> {
    const composition = await backend.createDocumentType('hide extra', {
      properties: ['extra'],
      isElement: true,
      variesByCulture,
    });
    const block = await backend.createDocumentType('hide block', {
      properties: [{ alias: 'title', variesByCulture }, { alias: 'secret', variesByCulture }, 'teaser'],
      compositions: [composition.id],
      isElement: true,
      variesByCulture,
    });
    await backend.putRules(block.id, { properties: { [block.properties[1]]: HIDE } });
    return { block, composition };
  }

  /** Creates a page with one property `blocks`, records the properties and opens the page. */
  async function openPageWith(page: Page, backend: Backend, dataType: string, value: unknown): Promise<void> {
    const type = await backend.createDocumentType('hide block page', { properties: [{ alias: 'blocks', dataType }] });
    const document = await backend.createPage('hide block page', type, undefined, [{ alias: 'blocks', value }]);
    await recordProperties(page);
    await openDocument(page, document);
  }

  /** Hides `title` too, or shows it again, through the package's applier. */
  async function switchTitle(page: Page, denied: boolean): Promise<void> {
    const applied = await page.evaluate((isDenied) => {
      const detail = { part: 'content', alias: 'title', denied: isDenied, through: 'applier', applied: 0 };
      document.dispatchEvent(new CustomEvent('dtr-e2e-block-guard', { detail }));
      return detail.applied;
    }, denied);
    expect(applied, 'blocks the rule was applied to').toBeGreaterThan(0);
  }

  /** `secret` is hidden and stays so while a rule for `title` comes and goes. */
  async function expectHiddenAndFollowing(page: Page, block: Locator): Promise<void> {
    await expectProperties(block, ['title', 'teaser', 'extra'], ['secret']);
    await page.waitForTimeout(SETTLE_MS);

    for (let round = 1; round <= 3; round++) {
      await switchTitle(page, true);
      await expectProperties(block, ['teaser', 'extra'], ['title', 'secret']);
      await switchTitle(page, false);
      await expectProperties(block, ['title', 'teaser', 'extra'], ['secret']);
    }

    expect((await recordedProperties(page)).secret, 'secret was never there').toBeUndefined();
  }

  const dialog = (page: Page): Locator => page.locator('umb-workspace-modal');
  const block = (type: DocumentType, title: string) => ({
    contentType: type.id,
    values: [
      { alias: 'title', value: title },
      { alias: 'secret', value: 'secret' },
    ],
  });

  test('a hidden property is not there on first load in a block dialog', async ({ page, backend }) => {
    await delayRules(page);
    const { block: type } = await createHidingElementType(backend);
    const dataType = await backend.createBlockListDataType('hide blocks', type.id);
    await openPageWith(page, backend, dataType, blockListValue([block(type, 'One')]));

    await page.locator('umb-block-list-entry umb-ref-list-block').click();

    await expectHiddenAndFollowing(page, dialog(page));
  });

  test('a hidden property is not there on first load in an inline block', async ({ page, backend }) => {
    await delayRules(page);
    const { block: type } = await createHidingElementType(backend);
    const dataType = await backend.createBlockListDataType('hide blocks', type.id, { inline: true });
    await openPageWith(page, backend, dataType, blockListValue([block(type, 'One')]));

    await page.locator('umb-inline-list-block button#open-part').click();

    await expectHiddenAndFollowing(page, page.locator('umb-inline-list-block'));
  });

  /** Opens a page with two inline blocks, opens the first and drags it below the other. Returns it. */
  async function dragOpenBlock(page: Page, backend: Backend): Promise<{ moved: Locator; other: Locator }> {
    const { block: type } = await createHidingElementType(backend);
    const dataType = await backend.createBlockListDataType('hide blocks', type.id, { inline: true });
    // High enough for both blocks when they are open: the drag does not scroll.
    await page.setViewportSize({ width: 1280, height: 2000 });
    await openPageWith(page, backend, dataType, blockListValue([block(type, 'One'), block(type, 'Two')]));
    const entries = page.locator('umb-block-list-entry');
    await expect(entries).toHaveCount(2);
    const keys = () => entries.evaluateAll((all) => all.map((entry) => (entry as unknown as { contentKey: string }).contentKey));
    const [one, two] = await keys();
    await entries.nth(0).locator('button#open-part').click();
    await expectProperties(entries.nth(0), ['title', 'teaser', 'extra'], ['secret']);

    await drag(page, entries.nth(0).locator('button#open-part'), entries.nth(1).locator('button#open-part'));

    await expect.poll(keys, 'the blocks changed places').toEqual([two, one]);
    return { moved: entries.nth(1), other: entries.nth(0) };
  }

  test('a hidden property in a block stays hidden after the blocks are dragged into another order', async ({ page, backend }) => {
    const { moved, other } = await dragOpenBlock(page, backend);

    await expectProperties(moved, ['title', 'teaser', 'extra'], ['secret']);
    // Close it and open it again.
    await moved.locator('button#open-part').click();
    await expect(contentProperty(moved, 'title')).toHaveCount(0);
    await moved.locator('button#open-part').click();
    await expectProperties(moved, ['title', 'teaser', 'extra'], ['secret']);

    await other.locator('button#open-part').click();
    await expectHiddenAndFollowing(page, other);
    await expectProperties(moved, ['title', 'teaser', 'extra'], ['secret']);
  });

  // Umbraco destroys the contexts of a block that is dragged (`umbDestroyOnDisconnect` on the block list entry, in
  // `property-editor-ui-block-list.element.ts`) and nothing creates them again: what is hidden stays hidden, but the
  // block follows no change of a rule any more, until the page's editor is built again (another tab and back). Seen on
  // Umbraco 17.9.0.
  test.fixme('a property in a block that was dragged follows a rule that changes afterwards', async ({ page, backend }) => {
    const { moved } = await dragOpenBlock(page, backend);

    await expectHiddenAndFollowing(page, moved);
  });

  /** With the mouse, below the target. */
  async function drag(page: Page, source: Locator, target: Locator): Promise<void> {
    await source.scrollIntoViewIfNeeded();
    const from = (await source.boundingBox())!;
    await page.mouse.move(from.x + from.width / 2, from.y + from.height / 2);
    await page.mouse.down();
    await page.mouse.move(from.x + from.width / 2, from.y + from.height / 2 + 20, { steps: 5 });
    const to = (await target.boundingBox())!;
    await page.mouse.move(to.x + to.width / 2, to.y + to.height - 3, { steps: 20 });
    // The blocks change places under the pointer. The browser cancels the drag, and Umbraco puts them back, when the mouse
    // is released before the list has seen the pointer again.
    await page.waitForTimeout(250);
    await page.mouse.move(to.x + to.width / 2 + 10, to.y + to.height - 5, { steps: 5 });
    await page.waitForTimeout(250);
    await page.mouse.up();
  }

  for (const inline of [false, true]) {
    test(`a hidden property in a block stays hidden in a single block, ${inline ? 'inline' : 'in its dialog'}`, async ({
      page,
      backend,
    }) => {
      const { block: type } = await createHidingElementType(backend);
      const dataType = await backend.createSingleBlockDataType('hide single', type.id, { inline });
      await openPageWith(page, backend, dataType, singleBlockValue(block(type, 'One')));

      await page.locator(inline ? 'umb-inline-single-block button#open-part' : 'umb-ref-single-block').click();

      await expectHiddenAndFollowing(page, inline ? page.locator('umb-inline-single-block') : dialog(page));
    });
  }

  test('a hidden property in a block stays hidden in a block of a rich text editor, in its dialog', async ({ page, backend }) => {
    const { block: type } = await createHidingElementType(backend);
    const dataType = await backend.createRichTextDataType('hide rich text', type.id);
    await openPageWith(page, backend, dataType, richTextValue([block(type, 'One')]));

    await page.locator('umb-rte-block umb-ref-rte-block').click();

    await expectHiddenAndFollowing(page, dialog(page));
  });

  test('a hidden property stays hidden in a block whose composition fails to load', async ({ page, backend }) => {
    const { block: type, composition } = await createHidingElementType(backend);
    const dataType = await backend.createBlockListDataType('hide blocks', type.id);
    await page.route(
      (url) => url.pathname.includes('/document-type/') && url.href.includes(composition.id),
      (route) => route.fulfill({ status: 500 }),
    );
    await openPageWith(page, backend, dataType, blockListValue([block(type, 'One')]));

    await page.locator('umb-block-list-entry umb-ref-list-block').click();

    await expect(contentProperty(dialog(page), 'teaser')).toBeVisible({ timeout: FAILED_STRUCTURE_MS });
    await page.waitForTimeout(SETTLE_MS);
    await expectProperties(dialog(page), ['title', 'teaser'], ['secret']);
    expect((await recordedProperties(page)).secret, 'secret was never there').toBeUndefined();
  });

  for (const inline of [false, true]) {
    test(`a hidden property in a block on a page that varies by language stays hidden, in both languages, ${
      inline ? 'inline' : 'in its dialog'
    }`, async ({ page, backend }) => {
      const { first, second } = await backend.createSecondLanguage();
      const cultures = [first.isoCode, second.isoCode];
      const { block: type } = await createHidingElementType(backend, { variesByCulture: true });
      const dataType = await backend.createBlockListDataType('hide blocks', type.id, { inline });
      const pageType = await backend.createDocumentType('hide languages', {
        properties: [
          { alias: 'pageSecret', variesByCulture: true },
          { alias: 'pageTitle', variesByCulture: true },
          { alias: 'blocks', dataType },
        ],
        variesByCulture: true,
      });
      await backend.putRules(pageType.id, { properties: { [pageType.properties[0]]: HIDE } });
      const values = cultures.flatMap((culture) => [
        { alias: 'title', value: `Title ${culture}`, culture },
        { alias: 'secret', value: 'secret', culture },
      ]);
      const document = await backend.createPage(
        'hide languages',
        pageType,
        undefined,
        [
          { alias: 'blocks', value: blockListValue([{ contentType: type.id, values }], cultures) },
          ...cultures.map((culture) => ({ alias: 'pageTitle', value: `Page ${culture}`, culture })),
        ],
        cultures,
      );
      await recordProperties(page);
      await openDocument(page, document);

      for (const language of [undefined, second, first]) {
        if (language) {
          await switchLanguage(page, language);
        }
        const { isoCode } = language ?? first;
        await expect(contentProperty(page, 'pageTitle').locator('input')).toHaveValue(`Page ${isoCode}`);
        await expectProperties(page, ['pageTitle', 'blocks'], ['pageSecret']);

        const opened = inline ? page.locator('umb-inline-list-block') : dialog(page);
        if (!inline) {
          // Just after the switch the block still links to the dialog in the other language, which switches back.
          await expect(page.locator('umb-block-list-entry a[href*="/umb-modal-workspace/"]').first()).toHaveAttribute(
            'href',
            new RegExp(`/${isoCode}/modal/`),
          );
          await page.locator('umb-block-list-entry umb-ref-list-block').click();
        } else {
          // It stays open when the language changes.
          if (!language) {
            await opened.locator('button#open-part').click();
          }
          await expect(opened.locator('umb-block-workspace-view-edit-content-no-router')).toBeVisible();
        }
        await expect(contentProperty(opened, 'title').locator('input')).toHaveValue(`Title ${isoCode}`);
        await expectHiddenAndFollowing(page, opened);
        if (!inline) {
          await opened.getByRole('button', { name: 'Close', exact: true }).click();
          await expect(opened).toHaveCount(0);
        }
      }

      const recorded = await recordedProperties(page);
      expect(recorded.pageSecret, 'pageSecret was never there').toBeUndefined();
      expect(recorded.title.most, 'title is never there twice').toBe(1);
    });
  }

  /** Switches the open page to another language with the selector in its header. */
  async function switchLanguage(page: Page, language: Language): Promise<void> {
    await page.locator('umb-workspace-split-view-variant-selector, umb-document-workspace-split-view-variant-selector').locator('#toggle').click();
    await page.locator('.culture-variant').filter({ hasText: language.name }).locator('.switch-button').click();
    await expect(page).toHaveURL(new RegExp(`/${language.isoCode}(/|$)`));
  }
});
