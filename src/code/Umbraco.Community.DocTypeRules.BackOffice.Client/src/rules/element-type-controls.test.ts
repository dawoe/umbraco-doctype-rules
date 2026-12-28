import { describe, expect, it } from 'vitest';
import { UmbArrayState } from '@umbraco-cms/backoffice/observable-api';
import { isForElementTypes, observeHasElementTypeControls } from './element-type-controls.js';
import type { ManifestDocTypeRulesDocumentEditor } from './extension-types.js';

const control = (alias: string, meta?: ManifestDocTypeRulesDocumentEditor['meta']): ManifestDocTypeRulesDocumentEditor => ({
  type: 'docTypeRulesDocumentEditor',
  alias,
  name: alias,
  meta,
});

describe('isForElementTypes', () => {
  it.each([
    [undefined, false],
    [{}, false],
    [{ forElementTypes: false }, false],
    [{ forElementTypes: true }, true],
  ])('with meta %o is %s', (meta, expected) => {
    expect(isForElementTypes(control('a', meta))).toBe(expected);
  });
});

describe('observeHasElementTypeControls', () => {
  it('follows the registered document controls', () => {
    const controls = new UmbArrayState<ManifestDocTypeRulesDocumentEditor>([], (x) => x.alias);
    const types: string[] = [];
    const seen: boolean[] = [];

    observeHasElementTypeControls({
      byType: (type) => {
        types.push(type);
        return controls.asObservable();
      },
    }).subscribe((has) => seen.push(has));
    controls.appendOne(control('a'));
    controls.appendOne(control('b', { forElementTypes: true }));
    controls.removeOne('b');

    expect(types).toEqual(['docTypeRulesDocumentEditor']);
    expect(seen).toEqual([false, true, false]);
  });
});
