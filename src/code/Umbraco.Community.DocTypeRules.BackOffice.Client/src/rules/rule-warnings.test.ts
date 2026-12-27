import { nothing } from 'lit';
import { describe, expect, it, vi } from 'vitest';
import { documentWarnings, propertyWarnings } from './rule-warnings.js';
import type { RuleWarning } from './types.js';
import { renderWarnings } from './views/render-warnings.js';

// Umbraco's module only hands out Lit, and does not load here.
vi.mock('@umbraco-cms/backoffice/external/lit', () => import('lit'));

const own: RuleWarning = { code: 'own', message: 'About the property.', propertyKey: 'p1' };
const other: RuleWarning = { code: 'other', message: 'About another property.', propertyKey: 'p2' };
const document: RuleWarning = { code: 'document', message: 'About the document type.' };
const container: RuleWarning = { code: 'container', message: 'About a tab.', propertyKey: null, containerKey: 'c1' };
const all = [own, other, document, container];

describe('rule warnings', () => {
  it('a property gets only its own', () => {
    expect(propertyWarnings(all, 'p1')).toEqual([own]);
    expect(propertyWarnings(all, undefined)).toEqual([]);
  });

  it('the document type gets its own and those of tabs and groups', () => {
    expect(documentWarnings(all)).toEqual([document, container]);
  });

  it('nothing is rendered without warnings', () => {
    expect(renderWarnings([])).toBe(nothing);
    expect(renderWarnings([own])).not.toBe(nothing);
  });
});
