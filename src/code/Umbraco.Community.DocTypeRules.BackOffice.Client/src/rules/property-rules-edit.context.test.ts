import { beforeEach, describe, expect, it, vi } from 'vitest';
import { UmbStringState } from '@umbraco-cms/backoffice/observable-api';
import { DocTypeRulesPropertyEditContext } from './property-rules-edit.context.js';

const mocks = vi.hoisted(() => ({ contexts: new Map<unknown, unknown>() }));

vi.mock('@umbraco-cms/backoffice/class-api', () => ({
  UmbContextBase: class {
    consumeContext(token: unknown, callback: (context: unknown) => void) {
      callback(mocks.contexts.get(token));
    }
    observe(source: { subscribe(callback: (value: unknown) => void): unknown } | undefined, callback: (value: unknown) => void) {
      source?.subscribe(callback);
    }
  },
}));
vi.mock('@umbraco-cms/backoffice/modal', () => ({ UMB_MODAL_CONTEXT: 'modal' }));
vi.mock('@umbraco-cms/backoffice/property-type', () => ({ UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT: 'property-type' }));
vi.mock('./rules-workspace.context-token.js', () => ({ UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT: 'rules' }));

const settled = () => new Promise((resolve) => setTimeout(resolve));

const setup = () => {
  const hold = { keep: vi.fn(), discard: vi.fn() };
  const holdProperty = vi.fn(() => hold);
  const unique = new UmbStringState<string | undefined>(undefined);
  let submit!: () => void;
  let cancel!: () => void;
  const submitted = new Promise<void>((resolve, reject) => {
    submit = resolve;
    cancel = () => reject({ type: 'close' });
  });
  mocks.contexts
    .set('modal', { onSubmit: () => submitted })
    .set('property-type', { unique: unique.asObservable() })
    .set('rules', { holdProperty });
  new DocTypeRulesPropertyEditContext({} as never);

  return { hold, holdProperty, unique, submit, cancel };
};

describe('DocTypeRulesPropertyEditContext', () => {
  beforeEach(() => mocks.contexts.clear());

  it('holds the rules of the property once its key is known', () => {
    const { holdProperty, unique } = setup();

    expect(holdProperty).not.toHaveBeenCalled();
    unique.setValue('p');
    expect(holdProperty.mock.calls).toEqual([['p']]);
  });

  it('keeps the rule edits when the property settings are submitted', async () => {
    const { hold, unique, submit } = setup();
    unique.setValue('p');

    submit();
    await settled();

    expect(hold.keep).toHaveBeenCalledOnce();
    expect(hold.discard).not.toHaveBeenCalled();
  });

  it('discards the rule edits when the property settings are closed', async () => {
    const { hold, unique, cancel } = setup();
    unique.setValue('p');

    cancel();
    await settled();

    expect(hold.discard).toHaveBeenCalledOnce();
    expect(hold.keep).not.toHaveBeenCalled();
  });
});
