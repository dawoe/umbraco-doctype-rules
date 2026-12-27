import { describe, expect, it, vi } from 'vitest';
import { applyPropertyIdentity, propertyIdentity, rulesViewState } from './rules-view-state.js';

describe('rulesViewState', () => {
  it.each([
    [false, false, 'loading'],
    [true, false, 'ready'],
    [false, true, 'failed'],
  ] as const)('ready %s and failed %s shows %s', (ready, failed, expected) => {
    expect(rulesViewState(ready, failed)).toBe(expected);
  });

  it.each([
    [false, false],
    [true, false],
    [false, true],
  ])('shows no controls for an element type, with ready %s and failed %s', (ready, failed) => {
    expect(rulesViewState(ready, failed, true)).toBe('element');
  });

  it.each([
    [false, false, 'loading'],
    [true, false, 'ready'],
    [false, true, 'failed'],
  ] as const)('treats an element type with controls like another type: ready %s, failed %s', (ready, failed, expected) => {
    expect(rulesViewState(ready, failed, true, true)).toBe(expected);
  });

  it('ignores the controls for element types on a type that is not one', () => {
    expect(rulesViewState(true, false, false, true)).toBe('ready');
    expect(rulesViewState(false, false, false, true)).toBe('loading');
  });
});

describe('propertyIdentity', () => {
  it('is the key and alias of the property', () => {
    expect(propertyIdentity({ unique: 'p', alias: 'title' })).toEqual({ propertyUnique: 'p', propertyAlias: 'title' });
  });

  it('keeps the client key of a property that is not saved and has no alias yet', () => {
    expect(propertyIdentity({ unique: 'client-id', alias: '' })).toEqual({ propertyUnique: 'client-id', propertyAlias: '' });
  });

  it('is undefined while the property is not loaded', () => {
    expect(propertyIdentity(undefined)).toBeUndefined();
  });
});

describe('applyPropertyIdentity', () => {
  it('sets the properties and the attributes on the element', () => {
    const element = { setAttribute: vi.fn() };

    applyPropertyIdentity(element as never, { propertyUnique: 'p', propertyAlias: 'title' });

    expect(element).toMatchObject({ propertyUnique: 'p', propertyAlias: 'title' });
    expect(element.setAttribute.mock.calls).toEqual([
      ['propertyUnique', 'p'],
      ['propertyAlias', 'title'],
    ]);
  });
});
