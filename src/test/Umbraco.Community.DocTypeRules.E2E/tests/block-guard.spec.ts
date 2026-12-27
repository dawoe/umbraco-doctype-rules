// Does a property inside a block follow Umbraco's property view guard every time a rule is switched on and off?
// The rules that hide a property in a block depend on it, and Umbraco's own property list of a block gets it wrong: the
// package's block rules context (`BlockPropertyListHold`) makes it right. Run these tests for every Umbraco version.
// The probe `block-guard-probe.js` of the test site puts the rule on the guard and writes back what the guard holds, so
// a failure tells the guard from the property list.
import { blockGridValue, blockListValue, expect, openDocument, test, type Backend, type DocumentType } from './helpers';
import type { Locator, Page } from '@playwright/test';

const ROUNDS = 5;
/** Longer than Umbraco takes for everything else, so that the composition is the last to arrive. */
const LATE_MS = 3000;
/** The limit of the package, `BLOCK_STRUCTURE_WAIT_LIMIT_MS`, and time for the rest. */
const FAILED_STRUCTURE_MS = 10_000 + 5_000;
const PROPERTY = 'umb-block-workspace-view-edit-property';

type Part = 'content' | 'settings';

interface Situation {
  /** Where the block opens: under its own name in the page, or in a dialog. */
  inline?: boolean;
  /** The test adds the block: to a page without blocks, or below a block of the same type, whose rules are here already. */
  added?: 'first' | 'second';
  /** The composition of the element type arrives late. */
  late?: boolean;
  /** The composition of the element type fails to load. */
  failing?: boolean;
  grid?: boolean;
  /** The part that has the properties; the other one gets an element type without the property names of the tests. */
  part?: Part;
  /** A rule denies `title` before the block opens. */
  denied?: boolean;
}

/** The properties of the block, `title` and `teaser`, and `extra` from a composition. */
async function createElementType(backend: Backend): Promise<{ block: DocumentType; composition: DocumentType }> {
  const composition = await backend.createDocumentType('block extra', { properties: ['extra'], isElement: true });
  const block = await backend.createDocumentType('block', {
    properties: ['title', 'teaser'],
    compositions: [composition.id],
    isElement: true,
  });

  return { block, composition };
}

/** Opens a page with one block, and the block. Returns the element that has the properties of the block. */
async function openBlock(page: Page, backend: Backend, situation: Situation): Promise<Locator> {
  const { inline = false, added, late = false, failing = false, grid = false, part = 'content', denied = false } = situation;
  const { block, composition } = await createElementType(backend);
  const withTitle = { contentType: block.id, values: [{ alias: 'title', value: 'One' }] };
  let dataType: string;
  let value: unknown;

  if (part === 'settings') {
    const content = await backend.createDocumentType('block content', { properties: ['body'], isElement: true });
    dataType = await backend.createBlockListDataType('blocks', content.id, { inline, settings: block.id });
    value = blockListValue([{ contentType: content.id, values: [], settings: withTitle }]);
  } else if (grid) {
    dataType = await backend.createBlockGridDataType('blocks', block.id);
    value = blockGridValue([withTitle]);
  } else {
    dataType = await backend.createBlockListDataType('blocks', block.id, { inline });
    value = blockListValue([withTitle]);
  }

  const type = await backend.createDocumentType('block page', { properties: [{ alias: 'blocks', dataType }] });
  const document = await backend.createPage('block page', type, undefined, added === 'first' ? [] : [{ alias: 'blocks', value }]);

  if (denied) {
    await page.addInitScript((key) => Object.assign(window, { dtrE2eDeniedProperty: key }), block.properties[0]);
  }
  const isComposition = (url: URL) => url.pathname.includes('/document-type/') && url.href.includes(composition.id);
  if (failing) {
    await page.route(isComposition, (route) => route.fulfill({ status: 500 }));
  }
  if (late) {
    await page.route(
      isComposition,
      async (route) => {
        await new Promise((resolve) => setTimeout(resolve, LATE_MS));
        await route.continue();
      },
    );
  }

  await recordProperties(page);
  await openDocument(page, document);

  if (added) {
    if (added === 'second') {
      await expect(page.locator('umb-inline-list-block button#open-part')).toBeVisible();
    }
    // An inline block opens when it is added.
    await page.locator('umb-property-editor-ui-block-list uui-button-group > uui-button').first().click();
  } else if (inline) {
    await page.locator('umb-inline-list-block button#open-part').click();
  } else {
    await page.locator(grid ? 'umb-block-grid-entry umb-ref-grid-block' : 'umb-block-list-entry umb-ref-list-block').click();
  }

  const root = page.locator(inline ? 'umb-inline-list-block' : 'umb-workspace-modal').nth(added === 'second' ? 1 : 0);
  if (part === 'settings') {
    await root.getByRole('tab', { name: 'Settings', exact: true }).click();
  }
  return root;
}

/** Counts, per property, how often it was put on the page and how many were there at the same time at most. */
async function recordProperties(page: Page): Promise<void> {
  await page.addInitScript((name) => {
    const seen: Record<string, { attached: number; now: number; most: number }> = {};
    Object.assign(window, { dtrE2eProperties: seen });
    const define = customElements.define;
    customElements.define = function (tag: string, element: CustomElementConstructor, options?: ElementDefinitionOptions) {
      if (tag === name) {
        const { connectedCallback, disconnectedCallback } = element.prototype;
        element.prototype.connectedCallback = function () {
          const count = (seen[this.property?.alias] ??= { attached: 0, now: 0, most: 0 });
          count.attached++;
          count.most = Math.max(count.most, ++count.now);
          connectedCallback.call(this);
        };
        element.prototype.disconnectedCallback = function () {
          seen[this.property?.alias].now--;
          disconnectedCallback.call(this);
        };
      }
      define.call(this, tag, element, options);
    };
  }, PROPERTY);
}

const recorded = (page: Page): Promise<Record<string, { attached: number; most: number }>> =>
  page.evaluate(() => (window as unknown as { dtrE2eProperties: Record<string, { attached: number; most: number }> }).dtrE2eProperties);

const property = (block: Locator, label: string): Locator => block.locator(PROPERTY).filter({ hasText: label });

async function switchRule(page: Page, part: Part, denied: boolean): Promise<void> {
  await page.evaluate(
    (detail) => document.dispatchEvent(new CustomEvent('dtr-e2e-block-guard', { detail })),
    { part, alias: 'title', denied },
  );
  // Every block workspace has a probe, and all of them get the event: the last one is of the block that opened last.
  await expect(page.getByTestId('dtr-e2e-block-guard').last()).toHaveText(denied ? 'denied' : 'permitted');
}

/** Waits until the properties are there, and then until the structure has settled. */
async function expectProperties(page: Page, block: Locator, labels: string[]): Promise<void> {
  for (const label of labels) {
    await expect(property(block, label)).toBeVisible();
  }
  await page.waitForTimeout(2000);
}

async function expectRounds(page: Page, block: Locator, part: Part): Promise<void> {
  for (let round = 1; round <= ROUNDS; round++) {
    await switchRule(page, part, true);
    await expect.soft(property(block, 'title'), `round ${round}: title is hidden when denied`).toHaveCount(0);
    await expect.soft(property(block, 'teaser'), `round ${round}: teaser stays when title is denied`).toBeVisible();
    await expect.soft(property(block, 'extra'), `round ${round}: extra stays when title is denied`).toBeVisible();

    await switchRule(page, part, false);
    await expect.soft(property(block, 'title'), `round ${round}: title is back once when permitted`).toHaveCount(1);
  }

  for (const [alias, { most }] of Object.entries(await recorded(page))) {
    expect.soft(most, `${alias} is never there twice`).toBe(1);
  }
}

async function expectTitleFollowsTheGuard(page: Page, block: Locator, part: Part = 'content'): Promise<void> {
  await expectProperties(page, block, ['title', 'teaser', 'extra']);
  await expectRounds(page, block, part);
}

/** For a rule that was there before the block opened. */
async function expectTitleStaysAwayUntilPermitted(page: Page, block: Locator): Promise<void> {
  await expectProperties(page, block, ['teaser', 'extra']);
  await expect.soft(property(block, 'title'), 'title is not there').toHaveCount(0);
  expect.soft((await recorded(page)).title, 'title was never there').toBeUndefined();

  await switchRule(page, 'content', false);
  await expect.soft(property(block, 'title'), 'title appears when permitted').toHaveCount(1);
  expect.soft((await recorded(page)).title?.attached, 'title appears once').toBe(1);
  await expectRounds(page, block, 'content');
}

// A property that does not follow costs the full wait in every round.
test.beforeEach(() => test.slow());

test('a property in a block dialog follows a guard rule every time', async ({ page, backend }) => {
  await expectTitleFollowsTheGuard(page, await openBlock(page, backend, {}));
});

test('a property in an inline block follows a guard rule every time', async ({ page, backend }) => {
  await expectTitleFollowsTheGuard(page, await openBlock(page, backend, { inline: true }));
});

// Which tests tell what, when you check another Umbraco version (seen on 17.9.0, with `hold.start()` left out):
// - "follows", late composition (both) and added below another block: fail without the hold.
// - "follows", just added to a page without blocks: fails only when the loading rule (`DocTypeRules.Loading`) is off too,
//   because it covers for the hold while the rules of the new block are on their way.
// - "after the structure changed", below: fails without the repair.
// - "a block whose composition fails to load", below: fails when the hold has no time limit.
// - All others pass either way, also every "stays away": they show that the hold does no harm.
const besidesOnePass: Array<[string, Situation]> = [
  ['an inline block that was just added', { inline: true, added: 'first' }],
  ['an inline block that was just added below another one', { inline: true, added: 'second' }],
  ['an inline block with a late composition', { inline: true, late: true }],
  ['a block dialog with a late composition', { late: true }],
];

for (const [where, situation] of besidesOnePass) {
  test(`a property in ${where} follows a guard rule every time`, async ({ page, backend }) => {
    await expectTitleFollowsTheGuard(page, await openBlock(page, backend, situation));
  });

  test(`a property in ${where} stays away when a rule was there first`, async ({ page, backend }) => {
    await expectTitleStaysAwayUntilPermitted(page, await openBlock(page, backend, { ...situation, denied: true }));
  });
}

test('a property follows a guard rule every time after the structure of the open block changed', async ({ page, backend }) => {
  const block = await openBlock(page, backend, { inline: true });
  await expectProperties(page, block, ['title', 'teaser', 'extra']);

  await page.evaluate(() => document.dispatchEvent(new CustomEvent('dtr-e2e-block-structure')));
  await expect(property(block, 'Changed by the test')).toHaveCount(1);

  await expectTitleFollowsTheGuard(page, block);
});

test('a block whose composition fails to load shows its own properties', async ({ page, backend }) => {
  const block = await openBlock(page, backend, { failing: true });

  await expect(property(block, 'title')).toBeVisible({ timeout: FAILED_STRUCTURE_MS });
  await expect(property(block, 'teaser')).toBeVisible();
});

test('a property of the settings part follows a guard rule every time', async ({ page, backend }) => {
  await expectTitleFollowsTheGuard(page, await openBlock(page, backend, { part: 'settings' }), 'settings');
});

test('a property of a block grid block in a dialog follows a guard rule every time', async ({ page, backend }) => {
  await expectTitleFollowsTheGuard(page, await openBlock(page, backend, { grid: true }));
});
