// Fails the run when a test left a document type, a data type, a page, a language, a user or a user group behind.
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

test('leaves no languages of the tests on the site', async ({ backend }) => {
  expect(await backend.getLeftoverLanguages()).toEqual([]);
});

test('leaves no users of the tests on the site', async ({ backend }) => {
  expect(await backend.getLeftoverUsers()).toEqual([]);
});

test('leaves no user groups of the tests on the site', async ({ backend }) => {
  expect(await backend.getLeftoverUserGroups()).toEqual([]);
});
