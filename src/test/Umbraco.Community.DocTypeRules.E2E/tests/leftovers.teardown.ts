// Fails the run when a test left a document type, a data type or a page behind.
import { expect, test } from './helpers';

test('leaves no document types of the tests on the site', async ({ backend }) => {
  expect(await backend.getLeftoverDocumentTypes()).toEqual([]);
});

test('leaves no pages of the tests on the site', async ({ backend }) => {
  expect(await backend.getLeftoverDocuments()).toEqual([]);
});

test('leaves no data types of the tests on the site', async ({ backend }) => {
  expect(await backend.getLeftoverDataTypes()).toEqual([]);
});
