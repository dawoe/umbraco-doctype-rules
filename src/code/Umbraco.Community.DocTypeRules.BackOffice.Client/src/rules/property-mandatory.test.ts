import { UmbObjectState } from '@umbraco-cms/backoffice/observable-api';
import { describe, expect, it } from 'vitest';
import { observePropertyMandatory } from './property-mandatory.js';

type Data = { validation?: { mandatory: boolean }; name?: string } | undefined;

const observeData = (initial: Data) => {
  const data = new UmbObjectState<Data>(initial);
  const seen: Array<boolean | undefined> = [];
  observePropertyMandatory({ data: data.asObservable() }).subscribe((mandatory) => seen.push(mandatory));

  return { data, seen };
};

describe('observePropertyMandatory', () => {
  it('follows the switch before a save', () => {
    const { data, seen } = observeData({ validation: { mandatory: false } });

    data.setValue({ validation: { mandatory: true } });
    data.setValue({ validation: { mandatory: false } });

    expect(seen).toEqual([false, true, false]);
  });

  it('emits only on a change', () => {
    const { data, seen } = observeData({ validation: { mandatory: true }, name: 'a' });

    data.setValue({ validation: { mandatory: true }, name: 'b' });

    expect(seen).toEqual([true]);
  });

  it('is undefined without data', () => {
    const { seen } = observeData(undefined);

    expect(seen).toEqual([undefined]);
  });
});
