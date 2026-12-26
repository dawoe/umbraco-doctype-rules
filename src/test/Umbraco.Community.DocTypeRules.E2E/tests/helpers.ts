// Shared by the rules tests. The test site has a marker extension (test-sites/Website-V17/App_Plugins/DocTypeRulesE2E)
// that stores the member `e2eMarker` through the package's rules contexts.
//
// The API requests are made here and not with `umbracoApi` of `@umbraco/playwright-testhelpers`: that reads its token
// from local storage, where Umbraco 17.9 no longer puts it (the tokens are cookies).
import { test as base, expect, type Locator, type Page, type Request, type Response } from '@playwright/test';
import { randomUUID } from 'crypto';
import { STORAGE_STATE } from '../playwright.config';

export { expect };

const MANAGEMENT_API = '/umbraco/management/api/v1';
const RULES_API = '/umbraco/doctyperules/api/v1';
/** As the backoffice does: the server reads the real token from the cookie. */
const HEADERS = { Authorization: 'Bearer [redacted]' };
/** Umbraco's built-in "Textstring" data type. */
const TEXTSTRING = '0cc0eba1-9960-42c9-bf9b-60e150b429ae';
/** Uncaught errors from here fail the test. */
const PACKAGE_BUNDLE = '/App_Plugins/DocTypeRules/';

export const saveFailedText = (name: string): string =>
  `The document type "${name}" was saved, but its rules were not. Save again to retry.`;
export const saveFailedAfterLeavingText = (name: string): string =>
  `The document type "${name}" was saved, but its rules were not. Open the document type and set its rules again.`;

export interface Rules {
  document: Record<string, unknown>;
  properties: Record<string, Record<string, unknown>>;
}

export interface DocumentType {
  id: string;
  name: string;
  alias: string;
  /** Keys of the properties, in the order they were asked for. */
  properties: string[];
}

export interface DocumentTypeOptions {
  properties?: string[];
  compositions?: string[];
}

/** Every document type and document the tests make has a name that starts with this. */
const NAME_PREFIX = 'DTR E2E ';

export function uniqueName(purpose: string): { name: string; alias: string } {
  const suffix = randomUUID().slice(0, 8);
  return { name: `${NAME_PREFIX}${purpose} ${suffix}`, alias: `dtrE2e${suffix}` };
}

/** Creates and reads test data over the APIs, and removes what was created, also through the backoffice. */
export class Backend {
  #documentTypes: string[] = [];
  #documents: string[] = [];

  constructor(private readonly page: Page) {
    page.on('response', (response) => this.#track(response));
  }

  async createDocumentType(purpose: string, options: DocumentTypeOptions = {}): Promise<DocumentType> {
    const { name, alias } = uniqueName(purpose);
    const id = randomUUID();
    const group = options.properties?.length ? randomUUID() : undefined;
    const properties = (options.properties ?? []).map((property, sortOrder) => ({
      id: randomUUID(),
      container: { id: group },
      sortOrder,
      alias: property,
      name: property,
      dataType: { id: TEXTSTRING },
      variesByCulture: false,
      variesBySegment: false,
      validation: { mandatory: false },
      appearance: { labelOnTop: false },
    }));

    const response = await this.page.request.post(`${MANAGEMENT_API}/document-type`, {
      headers: HEADERS,
      data: {
        id,
        alias,
        name,
        icon: 'icon-document',
        allowedAsRoot: true,
        variesByCulture: false,
        variesBySegment: false,
        isElement: false,
        properties,
        containers: group ? [{ id: group, name: 'Content', type: 'Group', sortOrder: 0 }] : [],
        allowedDocumentTypes: [],
        allowedTemplates: [],
        compositions: (options.compositions ?? []).map((composition) => ({
          documentType: { id: composition },
          compositionType: 'Composition',
        })),
        cleanup: { preventCleanup: false },
      },
    });
    expect(response.status(), await response.text()).toBe(201);
    this.#documentTypes.push(id);

    return { id, name, alias, properties: properties.map((property) => property.id) };
  }

  async createDocument(purpose: string, documentType: DocumentType): Promise<string> {
    const id = randomUUID();
    const response = await this.page.request.post(`${MANAGEMENT_API}/document`, {
      headers: HEADERS,
      data: {
        id,
        parent: null,
        documentType: { id: documentType.id },
        template: null,
        values: [],
        variants: [{ culture: null, segment: null, name: uniqueName(purpose).name }],
      },
    });
    expect(response.status(), await response.text()).toBe(201);
    this.#documents.push(id);

    return id;
  }

  async getDocumentType(id: string): Promise<{ name: string; alias: string; isElement: boolean }> {
    const response = await this.page.request.get(`${MANAGEMENT_API}/document-type/${id}`, { headers: HEADERS });
    expect(response.status()).toBe(200);
    return response.json();
  }

  async getRulesResponse(documentTypeId: string) {
    return this.page.request.get(`${RULES_API}/document-type/${documentTypeId}`, { headers: HEADERS });
  }

  async getRules(documentTypeId: string): Promise<Rules> {
    const response = await this.getRulesResponse(documentTypeId);
    expect(response.status()).toBe(200);
    return (await response.json()).rules;
  }

  /** Stores rules as the starting point of a test. */
  async putRules(documentTypeId: string, rules: Partial<Rules>): Promise<void> {
    const response = await this.page.request.put(`${RULES_API}/document-type/${documentTypeId}`, {
      headers: HEADERS,
      data: { rules: { schemaVersion: 1, document: {}, properties: {}, containers: {}, ...rules } },
    });
    expect(response.status(), await response.text()).toBe(200);
  }

  /** Names of the document types of the tests that are still on the site. The tests create them at the root. */
  async getLeftoverDocumentTypes(): Promise<string[]> {
    const response = await this.page.request.get(`${MANAGEMENT_API}/tree/document-type/root?skip=0&take=10000`, {
      headers: HEADERS,
    });
    expect(response.status()).toBe(200);
    const items: Array<{ name: string }> = (await response.json()).items;
    return items.map((item) => item.name).filter((name) => name.startsWith(NAME_PREFIX));
  }

  async cleanUp(): Promise<void> {
    const failures: string[] = [];

    for (const id of this.#documents.reverse()) {
      await this.#delete(`document/${id}`, failures);
    }
    // Newest first: a type that composes another goes before it.
    for (const id of this.#documentTypes.reverse()) {
      await this.#delete(`document-type/${id}`, failures);
    }
    expect(failures, 'test data that could not be deleted').toEqual([]);
  }

  /** Adds what went wrong to `failures`, so that one failed delete does not leave the rest behind. */
  async #delete(path: string, failures: string[]): Promise<void> {
    try {
      const response = await this.page.request.delete(`${MANAGEMENT_API}/${path}`, { headers: HEADERS });
      if (![200, 404].includes(response.status())) {
        failures.push(`${path}: ${response.status()}`);
      }
    } catch (error) {
      failures.push(`${path}: ${error}`);
    }
  }

  /** Remembers the document types that the backoffice creates, so that they are removed too. */
  #track(response: Response): void {
    const request = response.request();
    if (request.method() === 'POST' && response.status() === 201 && response.url().endsWith(`${MANAGEMENT_API}/document-type`)) {
      this.#documentTypes.push(request.postDataJSON().id);
    }
  }
}

/** The rules saves the page sends, from the moment of creation on. */
export function recordRulesSaves(page: Page): Request[] {
  const saves: Request[] = [];
  page.on('request', (request) => {
    if (request.method() === 'PUT' && request.url().includes(`${RULES_API}/document-type/`)) {
      saves.push(request);
    }
  });
  return saves;
}

export function waitForRulesSave(page: Page, documentTypeId?: string): Promise<Response> {
  return page.waitForResponse(
    (response) =>
      response.request().method() === 'PUT' &&
      response.url().includes(`${RULES_API}/document-type/${documentTypeId ?? ''}`),
    { timeout: 15_000 },
  );
}

/** Waits for Umbraco's own create (POST) or update (PUT) of a document type. */
export function waitForDocumentTypeSave(page: Page, method: 'POST' | 'PUT'): Promise<Response> {
  return page.waitForResponse(
    (response) => response.request().method() === method && response.url().includes(`${MANAGEMENT_API}/document-type`),
  );
}

export const saveButton = (page: Page): Locator => page.getByRole('button', { name: 'Save', exact: true });

/** Clicks Save (or presses Ctrl+S) and requires that the rules are sent afterwards and accepted. */
export async function saveWithRules(
  page: Page,
  documentTypeId?: string,
  save: () => Promise<void> = () => saveButton(page).click(),
): Promise<Response> {
  const rulesSaved = waitForRulesSave(page, documentTypeId);
  await save();
  const response = await rulesSaved;
  expect(response.status()).toBe(200);
  return response;
}

export async function openDocumentType(page: Page, documentTypeId: string): Promise<void> {
  await page.goto(`/umbraco/section/settings/workspace/document-type/edit/${documentTypeId}`);
  await expect(nameInput(page)).not.toHaveValue('');
}

/** Opens the document type of a document in the dialog that the document's Info tab links to. Returns the dialog. */
export async function openDocumentTypeDialog(page: Page, documentId: string, type: DocumentType): Promise<Locator> {
  await page.goto(`/umbraco/section/content/workspace/document/edit/${documentId}`);
  await page.getByRole('tab', { name: 'Info', exact: true }).click();
  await page.locator('uui-ref-node-document-type').filter({ hasText: type.name }).click();
  const dialog = page.locator('umb-workspace-modal');
  await expect(dialog.getByLabel('Enter a name...', { exact: true }).first()).toHaveValue(type.name);
  return dialog;
}

export async function openNewDocumentType(page: Page, preset: 'null' | 'element' = 'null'): Promise<void> {
  await page.goto(`/umbraco/section/settings/workspace/document-type/create/parent/document-type-root/null/${preset}`);
  await expect(nameInput(page)).toBeVisible();
}

export const nameInput = (page: Page): Locator => page.getByLabel('Enter a name...', { exact: true }).first();
export const rulesTab = (page: Page): Locator => page.getByRole('tab', { name: 'Rules', exact: true });
export const documentMarker = (page: Page): Locator => page.getByTestId('dtr-e2e-document-marker');
export const propertyMarker = (page: Page): Locator => page.getByTestId('dtr-e2e-property-marker');
export const discardDialog = (page: Page): Locator => page.locator('umb-discard-changes-modal');

export async function openRulesTab(page: Page): Promise<Locator> {
  await rulesTab(page).click();
  const marker = documentMarker(page);
  await expect(marker).toBeVisible();
  return marker;
}

/** The alias is derived from the name and locked; unlocks it and types another one. */
export async function setAlias(page: Page, alias: string): Promise<void> {
  const input = page.getByLabel('Enter alias...').first();
  if (!(await input.isEditable())) {
    await page.getByRole('button', { name: 'Unlock input' }).first().click();
  }
  await input.fill(alias);
}

/** Adds a Textstring property to the first group and returns its open settings dialog. */
export async function startAddingProperty(page: Page, name: string): Promise<Locator> {
  // The last "Add property" belongs to the group; the first is the one outside all groups.
  await page.getByLabel('Add property', { exact: true }).last().click();
  const dialog = page.locator('umb-property-type-workspace-editor');
  await dialog.getByLabel('Enter a name...', { exact: true }).fill(name);
  await dialog.getByRole('link', { name: 'Select Property Editor' }).click();
  await page.locator('umb-data-type-picker-flow-modal').getByText('Text Box').first().click();
  const configurations = page.locator('umb-data-type-picker-flow-data-type-picker-modal');
  await configurations.getByText('Textstring', { exact: true }).click();
  await expect(configurations).toHaveCount(0);
  return dialog;
}

export async function deleteProperty(page: Page, name: string): Promise<void> {
  const property = page.locator('umb-content-type-design-editor-property').filter({ hasText: name });
  await property.hover();
  await property.getByTestId('action:delete').click();
  await page.locator('umb-confirm-modal').getByRole('button', { name: 'Delete', exact: true }).click();
  await expect(property).toHaveCount(0);
}

export const test = base.extend<{ backend: Backend; browserErrors: void }>({
  // The backoffice renews its tokens when it loads, and the server revokes the session when an old refresh token is
  // used again. So every test hands the newest ones to the next.
  page: async ({ page }, use) => {
    await use(page);
    await page.context().storageState({ path: STORAGE_STATE });
  },

  // Automatic: a test that only creates through the backoffice needs the clean-up too.
  backend: [
    async ({ page }, use) => {
      const backend = new Backend(page);
      await use(backend);
      await backend.cleanUp();
    },
    { auto: true },
  ],

  // Collects console errors and uncaught errors of every test and reports them; uncaught errors of the package fail it.
  browserErrors: [
    async ({ page }, use, testInfo) => {
      const reported: string[] = [];
      const uncaughtInPackage: string[] = [];
      page.on('console', (message) => {
        if (message.type() === 'error') {
          reported.push(`console: ${message.text()} (${message.location().url})`);
        }
      });
      page.on('pageerror', (error) => {
        const text = `${error.message}\n${error.stack ?? ''}`;
        reported.push(`uncaught: ${text}`);
        if (text.includes(PACKAGE_BUNDLE)) {
          uncaughtInPackage.push(text);
        }
      });

      await use();

      if (reported.length > 0) {
        console.log(`Browser errors in "${testInfo.title}":\n  ${reported.join('\n  ')}`);
        await testInfo.attach('browser-errors', { body: reported.join('\n'), contentType: 'text/plain' });
      }
      expect(uncaughtInPackage, 'uncaught errors from the package bundle').toEqual([]);
    },
    { auto: true },
  ],
});
