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
/** Umbraco's built-in "List View - Content" data type: a document type that uses it shows its pages as a collection. */
const CONTENT_LIST_VIEW = 'c0808dd3-8133-4e4b-8ce8-e2bea84a96a4';
/**
 * A document type that is created just after a language was created or deleted can be unknown to the server (404) until
 * its cache is cleared, although it was stored. Seen on Umbraco 17.9.0 in 4 of 24 creates without this wait, in none with.
 */
const LANGUAGE_SETTLE_MS = 2000;
/** Uncaught errors from here fail the test. */
const PACKAGE_BUNDLE = '/App_Plugins/DocTypeRules/';

export const saveFailedText = (name: string): string =>
  `The document type "${name}" was saved, but its rules were not. Save again to retry.`;
export const saveFailedAfterLeavingText = (name: string): string =>
  `The document type "${name}" was saved, but its rules were not. Open the document type and set its rules again.`;

/** The headline of every refusal. */
export const REFUSAL_HEADLINE = 'Doctype Rules';

/** The texts of the server, as in `ProtectionMessages.cs`. */
export const cannotDeleteText = (page: string, type: string): string =>
  `"${page}" cannot be deleted: its document type "${type}" has the rule "Prevent delete". Switch the rule off on the document type first.`;
export const pagesBelowDeleteText = (page: string, count: number): string =>
  `"${page}" cannot be deleted: ${count} page(s) below it are protected by the rule "Prevent delete".`;
export const documentTypeOwnRuleText = (type: string, protectedType: string, count: number): string =>
  `The document type "${type}" cannot be deleted: "${protectedType}" has a protection rule and ${count} page(s) of that type exist. Switch the rules off first.`;

export interface Rules {
  document: Record<string, unknown>;
  properties: Record<string, Record<string, unknown>>;
  containers: Record<string, Record<string, unknown>>;
}

/** The rule "Show only when" of a property, as it is stored. */
export type ShowWhen = {
  trigger: string;
  comparison: 'equals' | 'notEquals' | 'contains' | 'notContains' | 'isEmpty' | 'isNotEmpty';
  value?: string;
};

export interface DocumentType {
  id: string;
  name: string;
  alias: string;
  /** Keys of the properties, in the order they were asked for. */
  properties: string[];
  /** Key of the group that has the properties. */
  group?: string;
}

/** The alias of a Textstring property, or a property with settings of its own. */
export type PropertyDefinition =
  | string
  | { alias: string; dataType?: string; mandatory?: boolean; variesByCulture?: boolean };

export type PropertyValue = { alias: string; value: unknown; culture?: string };

export type BlockPartDefinition = { contentType: string; values: PropertyValue[] };

export type BlockDefinition = BlockPartDefinition & { settings?: BlockPartDefinition };

export interface DocumentTypeOptions {
  properties?: PropertyDefinition[];
  isElement?: boolean;
  compositions?: string[];
  /** Keys of the document types that pages of this type may have below them. */
  allowedChildren?: string[];
  /** Shows the pages below as a collection. */
  collection?: boolean;
  variesByCulture?: boolean;
}

export interface Language {
  isoCode: string;
  name: string;
}

export interface Document {
  id: string;
  name: string;
}

/** Every document type, data type and document the tests make has a name that starts with this. */
const NAME_PREFIX = 'DTR E2E ';

export function uniqueName(purpose: string): { name: string; alias: string } {
  const suffix = randomUUID().slice(0, 8);
  return { name: `${NAME_PREFIX}${purpose} ${suffix}`, alias: `dtrE2e${suffix}` };
}

/** Creates and reads test data over the APIs, and removes what was created, also through the backoffice. */
export class Backend {
  #documentTypes: string[] = [];
  #elementTypes: string[] = [];
  #dataTypes: string[] = [];
  #documents: string[] = [];
  #languages: string[] = [];

  constructor(private readonly page: Page) {
    page.on('response', (response) => this.#track(response));
  }

  async createDocumentType(purpose: string, options: DocumentTypeOptions = {}): Promise<DocumentType> {
    const { name, alias } = uniqueName(purpose);
    const id = randomUUID();
    const group = options.properties?.length ? randomUUID() : undefined;
    const properties = (options.properties ?? [])
      .map((property) => (typeof property === 'string' ? { alias: property } : property))
      .map((property: Exclude<PropertyDefinition, string>, sortOrder) => ({
        id: randomUUID(),
        container: { id: group },
        sortOrder,
        alias: property.alias,
        name: property.alias,
        dataType: { id: property.dataType ?? TEXTSTRING },
        variesByCulture: property.variesByCulture ?? false,
        variesBySegment: false,
        validation: { mandatory: property.mandatory ?? false },
        appearance: { labelOnTop: false },
      }));
    const isElement = options.isElement ?? false;

    const response = await this.page.request.post(`${MANAGEMENT_API}/document-type`, {
      headers: HEADERS,
      data: {
        id,
        alias,
        name,
        icon: 'icon-document',
        allowedAsRoot: !isElement,
        variesByCulture: options.variesByCulture ?? false,
        variesBySegment: false,
        isElement,
        properties,
        containers: group ? [{ id: group, name: 'Content', type: 'Group', sortOrder: 0 }] : [],
        allowedDocumentTypes: (options.allowedChildren ?? []).map((child, sortOrder) => ({
          documentType: { id: child },
          sortOrder,
        })),
        collection: options.collection ? { id: CONTENT_LIST_VIEW } : null,
        allowedTemplates: [],
        compositions: (options.compositions ?? []).map((composition) => ({
          documentType: { id: composition },
          compositionType: 'Composition',
        })),
        cleanup: { preventCleanup: false },
      },
    });
    expect(response.status(), await response.text()).toBe(201);
    this.#rememberDocumentType(id, isElement);

    return { id, name, alias, properties: properties.map((property) => property.id), group };
  }

  /** Gives a property of a stored document type another data type. */
  async changeDataType(type: DocumentType, property: string, dataType: string): Promise<void> {
    const url = `${MANAGEMENT_API}/document-type/${type.id}`;
    const stored = await (await this.page.request.get(url, { headers: HEADERS })).json();
    const properties = stored.properties.map((item: { id: string }) =>
      item.id === property ? { ...item, dataType: { id: dataType } } : item,
    );
    const response = await this.page.request.put(url, { headers: HEADERS, data: { ...stored, properties } });
    expect(response.status(), await response.text()).toBe(200);
  }

  /** A block list with one kind of block, optionally with settings. Returns the key of the data type. */
  async createBlockListDataType(
    purpose: string,
    elementType: string,
    { inline = false, settings }: { inline?: boolean; settings?: string } = {},
  ): Promise<string> {
    return this.#createDataType(purpose, 'Umbraco.BlockList', 'Umb.PropertyEditorUi.BlockList', [
      {
        alias: 'blocks',
        value: [{ contentElementTypeKey: elementType, ...(settings && { settingsElementTypeKey: settings }) }],
      },
      { alias: 'useInlineEditingAsDefault', value: inline },
    ]);
  }

  /** A block grid with one kind of block, which opens in a dialog. Returns the key of the data type. */
  async createBlockGridDataType(purpose: string, elementType: string): Promise<string> {
    return this.#createDataType(purpose, 'Umbraco.BlockGrid', 'Umb.PropertyEditorUi.BlockGrid', [
      { alias: 'blocks', value: [{ contentElementTypeKey: elementType, allowAtRoot: true, allowInAreas: true }] },
      { alias: 'gridColumns', value: 12 },
    ]);
  }

  /** A single block editor with one kind of block. Returns the key of the data type. */
  async createSingleBlockDataType(
    purpose: string,
    elementType: string,
    { inline = false }: { inline?: boolean } = {},
  ): Promise<string> {
    return this.#createDataType(purpose, 'Umbraco.SingleBlock', 'Umb.PropertyEditorUi.BlockSingle', [
      { alias: 'blocks', value: [{ contentElementTypeKey: elementType }] },
      { alias: 'useInlineEditingAsDefault', value: inline },
    ]);
  }

  /** A rich text editor with one kind of block, which opens in a dialog. Returns the key of the data type. */
  async createRichTextDataType(purpose: string, elementType: string): Promise<string> {
    return this.#createDataType(purpose, 'Umbraco.RichText', 'Umb.PropertyEditorUi.Tiptap', [
      { alias: 'blocks', value: [{ contentElementTypeKey: elementType }] },
      { alias: 'extensions', value: ['Umb.Tiptap.RichTextEssentials', 'Umb.Tiptap.Block'] },
      { alias: 'toolbar', value: [[['Umb.Tiptap.Toolbar.BlockPicker']]] },
    ]);
  }

  /** A dropdown with one choice. Returns the key of the data type. */
  async createDropdownDataType(purpose: string, items: string[]): Promise<string> {
    return this.#createDataType(purpose, 'Umbraco.DropDown.Flexible', 'Umb.PropertyEditorUi.Dropdown', [
      { alias: 'multiple', value: false },
      { alias: 'items', value: items },
    ]);
  }

  /** The key of a data type that the site has already, such as Umbraco's own "True/false". */
  async findDataType(name: string): Promise<string> {
    const response = await this.page.request.get(`${MANAGEMENT_API}/tree/data-type/root?skip=0&take=10000`, {
      headers: HEADERS,
    });
    expect(response.status()).toBe(200);
    const items: Array<{ id: string; name: string }> = (await response.json()).items;
    const found = items.find((item) => item.name === name);
    expect(found, `the data type "${name}"`).toBeDefined();
    return found!.id;
  }

  async #createDataType(
    purpose: string,
    editorAlias: string,
    editorUiAlias: string,
    values: PropertyValue[],
  ): Promise<string> {
    const id = randomUUID();
    const response = await this.page.request.post(`${MANAGEMENT_API}/data-type`, {
      headers: HEADERS,
      data: { id, name: uniqueName(purpose).name, editorAlias, editorUiAlias, parent: null, values },
    });
    expect(response.status(), await response.text()).toBe(201);
    this.#dataTypes.push(id);

    return id;
  }

  async createDocument(purpose: string, documentType: DocumentType): Promise<string> {
    return (await this.createPage(purpose, documentType)).id;
  }

  /** As `createDocument`, also below another page, and returns the name too. The page is not published. */
  async createPage(
    purpose: string,
    documentType: DocumentType,
    parent?: Document,
    values: PropertyValue[] = [],
    cultures: Array<string | null> = [null],
  ): Promise<Document> {
    const id = randomUUID();
    const { name } = uniqueName(purpose);
    const response = await this.page.request.post(`${MANAGEMENT_API}/document`, {
      headers: HEADERS,
      data: {
        id,
        parent: parent ? { id: parent.id } : null,
        documentType: { id: documentType.id },
        template: null,
        values: values.map((value) => ({ culture: null, ...value, segment: null })),
        variants: cultures.map((culture) => ({ culture, segment: null, name })),
      },
    });
    expect(response.status(), await response.text()).toBe(201);
    this.#documents.push(id);

    return { id, name };
  }

  /** The default language of the site and one more, which goes with the test. */
  async createSecondLanguage(): Promise<{ first: Language; second: Language }> {
    const response = await this.page.request.get(`${MANAGEMENT_API}/language?skip=0&take=1000`, { headers: HEADERS });
    expect(response.status()).toBe(200);
    const languages: Array<Language & { isDefault: boolean }> = (await response.json()).items;
    // Never one that the site has already: it would be removed with the test.
    const isoCode = ['fo-FO', 'kl-GL', 'se-NO'].find((code) => !languages.some((language) => language.isoCode === code));
    expect(isoCode, 'a free language code').toBeDefined();
    const second = { isoCode: isoCode!, name: uniqueName('language').name };
    const created = await this.page.request.post(`${MANAGEMENT_API}/language`, {
      headers: HEADERS,
      data: { ...second, isDefault: false, isMandatory: false, fallbackIsoCode: null },
    });
    expect(created.status(), await created.text()).toBe(201);
    this.#languages.push(second.isoCode);
    await this.page.waitForTimeout(LANGUAGE_SETTLE_MS);

    return { first: languages.find((language) => language.isDefault)!, second };
  }

  async publish(document: Document): Promise<void> {
    const response = await this.page.request.put(`${MANAGEMENT_API}/document/${document.id}/publish`, {
      headers: HEADERS,
      data: { publishSchedules: [{ culture: null }] },
    });
    expect(response.status(), await response.text()).toBe(200);
  }

  async trash(document: Document): Promise<void> {
    const response = await this.page.request.put(`${MANAGEMENT_API}/document/${document.id}/move-to-recycle-bin`, {
      headers: HEADERS,
    });
    expect(response.status(), await response.text()).toBe(200);
  }

  /** The delete request as sent, for a test that expects a refusal. */
  async deleteDocument(document: Document) {
    return this.page.request.delete(`${MANAGEMENT_API}/document/${document.id}`, { headers: HEADERS });
  }

  async getDocument(document: Document): Promise<{ isTrashed: boolean; variants: Array<{ state: string }> }> {
    const response = await this.page.request.get(`${MANAGEMENT_API}/document/${document.id}`, { headers: HEADERS });
    expect(response.status()).toBe(200);
    return response.json();
  }

  /** Ids of the pages of a type directly below a page, or at the root of the content tree. */
  async getPagesOfType(documentType: DocumentType, parent?: Document): Promise<string[]> {
    const list = parent ? `children?parentId=${parent.id}&` : 'root?';
    const response = await this.page.request.get(`${MANAGEMENT_API}/tree/document/${list}skip=0&take=10000`, {
      headers: HEADERS,
    });
    expect(response.status()).toBe(200);
    const items: Array<{ id: string; documentType: { id: string } }> = (await response.json()).items;
    return items.filter((item) => item.documentType.id === documentType.id).map((item) => item.id);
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

  /** Stores "Show only when" for properties of a document type, by the key of the property. */
  async putShowWhen(documentTypeId: string, conditions: Record<string, ShowWhen>): Promise<void> {
    const properties = Object.entries(conditions).map(([key, condition]) => [key, { showWhen: [condition] }]);
    await this.putRules(documentTypeId, { properties: Object.fromEntries(properties) });
  }

  /** Names of the pages of the tests that are still in the content tree or the recycle bin, at their root. */
  async getLeftoverDocuments(): Promise<string[]> {
    const names: string[] = [];
    for (const tree of ['tree/document/root', 'recycle-bin/document/root']) {
      const response = await this.page.request.get(`${MANAGEMENT_API}/${tree}?skip=0&take=10000`, { headers: HEADERS });
      expect(response.status()).toBe(200);
      const items: Array<{ variants: Array<{ name: string }> }> = (await response.json()).items;
      names.push(...items.map((item) => item.variants[0].name));
    }
    return names.filter((name) => name.startsWith(NAME_PREFIX));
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

  /** Names of the data types of the tests that are still on the site. The tests create them at the root. */
  async getLeftoverDataTypes(): Promise<string[]> {
    const response = await this.page.request.get(`${MANAGEMENT_API}/tree/data-type/root?skip=0&take=10000`, {
      headers: HEADERS,
    });
    expect(response.status()).toBe(200);
    const items: Array<{ name: string }> = (await response.json()).items;
    return items.map((item) => item.name).filter((name) => name.startsWith(NAME_PREFIX));
  }

  /** Names of the languages of the tests that are still on the site. */
  async getLeftoverLanguages(): Promise<string[]> {
    const response = await this.page.request.get(`${MANAGEMENT_API}/language?skip=0&take=1000`, { headers: HEADERS });
    expect(response.status()).toBe(200);
    const items: Array<{ name: string }> = (await response.json()).items;
    return items.map((item) => item.name).filter((name) => name.startsWith(NAME_PREFIX));
  }

  async cleanUp(): Promise<void> {
    const failures: string[] = [];

    // Rules first: a protection rule refuses the deletes below.
    for (const id of [...this.#documentTypes, ...this.#elementTypes]) {
      await this.#removeRules(id, failures);
    }

    for (const id of this.#documents.reverse()) {
      await this.#delete(`document/${id}`, failures);
    }
    // Newest first: a type that composes another goes before it. Data types go after the document types that use them
    // and before the element types that they use.
    for (const id of this.#documentTypes.reverse()) {
      await this.#delete(`document-type/${id}`, failures);
    }
    for (const id of this.#dataTypes.reverse()) {
      await this.#delete(`data-type/${id}`, failures);
    }
    for (const id of this.#elementTypes.reverse()) {
      await this.#delete(`document-type/${id}`, failures);
    }
    for (const isoCode of this.#languages) {
      await this.#delete(`language/${isoCode}`, failures);
      // Not `page.waitForTimeout`: it throws when the page is closed already, and then nothing reports the failures.
      await new Promise((resolve) => setTimeout(resolve, LANGUAGE_SETTLE_MS));
    }
    expect(failures, 'test data that could not be deleted').toEqual([]);
  }

  async #removeRules(documentTypeId: string, failures: string[]): Promise<void> {
    try {
      // A test may have deleted the type already.
      if ((await this.page.request.get(`${MANAGEMENT_API}/document-type/${documentTypeId}`, { headers: HEADERS })).status() !== 404) {
        await this.putRules(documentTypeId, {});
      }
    } catch (error) {
      failures.push(`rules of ${documentTypeId}: ${error}`);
    }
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
      const { id, isElement } = request.postDataJSON();
      this.#rememberDocumentType(id, isElement);
    }
  }

  #rememberDocumentType(id: string, isElement: boolean): void {
    (isElement ? this.#elementTypes : this.#documentTypes).push(id);
  }
}

/** The value of a block list property, for `createPage`; with cultures when the element types vary by culture. */
export function blockListValue(blocks: BlockDefinition[], cultures?: string[]): unknown {
  return blockValue('Umbraco.BlockList', blocks, {}, cultures);
}

/** The value of a single block property, for `createPage`. */
export function singleBlockValue(block: BlockDefinition): unknown {
  return blockValue('Umbraco.SingleBlock', [block]);
}

/** The value of a rich text property, for `createPage`: a line of text and the blocks. */
export function richTextValue(blocks: BlockDefinition[]): unknown {
  const value = blockValue('Umbraco.RichText', blocks);
  const elements = value.contentData.map(({ key }) => `<umb-rte-block data-content-key="${key}"></umb-rte-block>`);
  return { markup: `<p>Text</p>${elements.join('')}`, blocks: value };
}

/** The value of a block grid property, for `createPage`: every block takes a full row. */
export function blockGridValue(blocks: BlockDefinition[]): unknown {
  return blockValue('Umbraco.BlockGrid', blocks, { columnSpan: 12, rowSpan: 1, areas: [] });
}

function blockValue(
  editorAlias: string,
  blocks: BlockDefinition[],
  layout: object = {},
  cultures: Array<string | null> = [null],
) {
  const keyed = blocks.map((block) => ({ ...block, key: randomUUID(), settingsKey: block.settings && randomUUID() }));
  const data = (key: string, { contentType, values }: BlockPartDefinition) => ({
    key,
    contentTypeKey: contentType,
    values: values.map((value) => ({ culture: null, ...value, segment: null })),
  });
  return {
    layout: {
      [editorAlias]: keyed.map(({ key, settingsKey }) => ({
        contentKey: key,
        ...(settingsKey && { settingsKey }),
        ...layout,
      })),
    },
    contentData: keyed.map((block) => data(block.key, block)),
    settingsData: keyed.flatMap(({ settings, settingsKey }) => (settings ? [data(settingsKey!, settings)] : [])),
    expose: keyed.flatMap(({ key }) => cultures.map((culture) => ({ contentKey: key, culture, segment: null }))),
  };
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

export const protectionSwitch = (page: Page, rule: 'unpublish' | 'delete'): Locator =>
  page.locator('doc-type-rules-protection-editor').getByTestId(`dtr-prevent-${rule}`);

export const displaySwitch = (page: Page, rule: 'preview' | 'links'): Locator =>
  page.locator('doc-type-rules-display-editor').getByTestId(`dtr-hide-${rule}`);

/** The dropdown with the creation restriction. */
export const creationMode = (page: Page): Locator =>
  page.locator('doc-type-rules-creation-editor').getByTestId('dtr-creation-mode').locator('select');
/** The picker with the boundary document types; only there for "Once under an ancestor". */
export const creationBoundaries = (page: Page): Locator =>
  page.locator('doc-type-rules-creation-editor').getByTestId('dtr-creation-boundaries');

/** The box "Show only when" in the open property settings. */
export const showWhenBox = (page: Page): Locator => page.getByTestId('dtr-show-when');
/** A dropdown of that box; `value` is one only when the trigger has options. */
export const showWhenSelect = (page: Page, part: 'trigger' | 'comparison' | 'value'): Locator =>
  showWhenBox(page).getByTestId(`dtr-show-when-${part}`).locator('select');
/** The text or number to compare with, for a trigger without options. */
export const showWhenInput = (page: Page): Locator => showWhenBox(page).getByTestId('dtr-show-when-value').locator('input');
/** The hint that the rule in the box is not complete. */
export const showWhenIncomplete = (page: Page): Locator => showWhenBox(page).getByTestId('dtr-show-when-incomplete');
/** The hint that the stored rule no longer fits its trigger. */
export const showWhenStale = (page: Page): Locator => showWhenBox(page).getByTestId('dtr-show-when-stale');
export const showWhenRemove = (page: Page): Locator => showWhenBox(page).getByTestId('dtr-show-when-remove');

/** Umbraco's Save and preview button of the open page. */
export const previewButton = (page: Page): Locator => page.locator('umb-save-and-preview-workspace-action');
/** Umbraco's Links box on the Info tab of the open page. */
export const linksBox = (page: Page): Locator => page.locator('umb-document-links-workspace-info-app');
export const infoTab = (page: Page): Locator => page.getByRole('tab', { name: 'Info', exact: true });
/** What the Info tab always shows; it tells that the tab is there. */
export const infoView = (page: Page): Locator => page.locator('umb-document-workspace-view-info');

/** Waits for the answer to the request for the effective rules of the page that is being opened. */
export function waitForEffectiveRules(page: Page): Promise<Response> {
  return page.waitForResponse((response) => response.url().includes(`${RULES_API}/effective`), { timeout: 15_000 });
}

type DocumentAction = 'Create' | 'MoveTo' | 'DuplicateTo' | 'Publish' | 'Unpublish' | 'RecycleBin.Trash' | 'Delete';

/** An action of an entity action menu, by the alias of Umbraco's action. */
export const entityAction = (menu: Locator, alias: DocumentAction): Locator =>
  menu.getByTestId(`entity-action:Umb.EntityAction.Document.${alias}`);

/** The menu opened last. Umbraco keeps the menus it built before in the page, hidden. */
const openedMenu = (page: Page): Locator => page.locator('umb-entity-action-list').filter({ visible: true }).last();

/** Opens the "..." menu of the tree item of a page. */
export async function openTreeMenu(page: Page, name: string): Promise<Locator> {
  // The button only shows while the pointer is on its item.
  await treeItemLink(page, name).hover();
  return openActionMenu(page, name);
}

/** Opens the "..." menu of the root of the content tree, which is the header of the sidebar. */
export async function openContentRootMenu(page: Page): Promise<Locator> {
  await page.getByRole('heading', { name: 'Content', exact: true }).hover();
  return openActionMenu(page, 'Content');
}

/** Opens the "..." menu of a collection card or a collection row, by the name of its page. */
export async function openActionMenu(page: Page, name: string): Promise<Locator> {
  await page.getByRole('button', { name: `View actions for '${name}'`, exact: true }).click();
  return openedMenu(page);
}

/** Opens the "..." menu of the header of the open workspace. */
export async function openWorkspaceMenu(page: Page): Promise<Locator> {
  const menu = openedMenu(page);
  // The button is there before it can open its menu, while the workspace loads.
  await expect(async () => {
    if (!(await menu.isVisible())) {
      await page.getByTestId('workspace:action-menu-button').click();
    }
    await expect(menu).toBeVisible({ timeout: 2_000 });
  }).toPass();
  return menu;
}

/** Opens the menu next to "Save and publish" of the open page. Returns its items. */
export async function openPublishMenu(page: Page): Promise<Locator> {
  const menu = page.locator('umb-workspace-action-menu').filter({ visible: true }).last();
  await menu.locator('#popover-trigger').click();
  return menu.locator('umb-workspace-action-menu-item');
}

export async function closeMenu(page: Page): Promise<void> {
  await page.keyboard.press('Escape');
  await expect(openedMenu(page)).toHaveCount(0);
}

export const treeItemLink = (page: Page, name: string): Locator => page.getByRole('link', { name, exact: true });

/** Shows the pages below a page in the tree of the sidebar. */
export async function expandTreeItem(page: Page, name: string): Promise<void> {
  await page.getByRole('button', { name: `Expand child items for ${name}`, exact: true }).click();
}

export const notification = (page: Page, text: string): Locator =>
  page.locator('uui-toast-notification').filter({ hasText: text });

export async function openDocument(page: Page, document: Document): Promise<void> {
  await page.goto(`/umbraco/section/content/workspace/document/edit/${document.id}`);
  await expect(nameInput(page)).toHaveValue(document.name);
}

/** A property in the content editor, on a page or in a block. */
export const contentProperty = (root: Page | Locator, alias: string): Locator => root.getByTestId(`property:${alias}`);

/** How often a property was put on the page, and how many were there at the same time at most. */
export type RecordedProperty = { attached: number; most: number };

/** Records the properties that the content editor shows, per alias, from the next page load on, by their element. */
export async function recordProperties(page: Page, element = 'umb-property'): Promise<void> {
  await page.addInitScript((name) => {
    const aliasOf = (property: { alias?: string; property?: { alias: string } }) => property.property?.alias ?? property.alias!;
    const seen: Record<string, { attached: number; now: number; most: number }> = {};
    Object.assign(window, { dtrE2eProperties: seen });
    const define = customElements.define;
    customElements.define = function (tag: string, element: CustomElementConstructor, options?: ElementDefinitionOptions) {
      if (tag === name) {
        const { connectedCallback, disconnectedCallback } = element.prototype;
        element.prototype.connectedCallback = function () {
          const count = (seen[aliasOf(this)] ??= { attached: 0, now: 0, most: 0 });
          count.attached++;
          count.most = Math.max(count.most, ++count.now);
          connectedCallback.call(this);
        };
        element.prototype.disconnectedCallback = function () {
          seen[aliasOf(this)].now--;
          disconnectedCallback.call(this);
        };
      }
      define.call(this, tag, element, options);
    };
  }, element);
}

export const recordedProperties = (page: Page): Promise<Record<string, RecordedProperty>> =>
  page.evaluate(() => (window as unknown as { dtrE2eProperties: Record<string, RecordedProperty> }).dtrE2eProperties);

/** Opens the settings of a property of the open document type. Returns the dialog. */
export async function openPropertySettings(page: Page, name: string): Promise<Locator> {
  await page
    .locator('umb-content-type-design-editor-property')
    .filter({ hasText: name })
    .getByTestId('action:editor-settings')
    .click();
  const dialog = page.locator('umb-property-type-workspace-editor');
  await expect(dialog).toBeVisible();
  return dialog;
}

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
