// Fails the run when a test left a document type behind.
import { expect, test } from './helpers';

test('leaves no document types of the tests on the site', async ({ backend }) => {
  expect(await backend.getLeftoverDocumentTypes()).toEqual([]);
});
