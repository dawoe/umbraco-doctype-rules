import { describe, expect, it, vi } from 'vitest';
import { UnsavedRulesGuard } from './unsaved-rules-guard.js';

const ownPath = 'edit/type-1';
const elsewhere = '/umbraco/section/content';

const setup = ({ rules = true, umbraco = false } = {}) => {
  const target = new EventTarget();
  let settle!: { confirm: () => void; cancel: () => void };
  const confirmDiscard = vi.fn(
    () => new Promise<void>((resolve, reject) => (settle = { confirm: resolve, cancel: () => reject({ type: 'close' }) })),
  );
  const go = (url: unknown) => {
    const event = new CustomEvent('willchangestate', { cancelable: true, detail: { url } });
    target.dispatchEvent(event);
    return event;
  };
  // Like the patched history.pushState: it announces the change again before it navigates.
  const arrived = vi.fn();
  const navigate = vi.fn((url: string) => {
    if (!go(url).defaultPrevented) {
      arrived(url);
    }
  });
  const guard = new UnsavedRulesGuard({
    hasUnsavedRules: () => rules,
    hasUmbracoChanges: () => umbraco,
    getOwnPaths: () => ['create/parent', ownPath],
    confirmDiscard,
    navigate,
    target,
  });

  return { guard, target, go, confirmDiscard, navigate, arrived, confirm: () => settle.confirm(), cancel: () => settle.cancel() };
};

const settled = () => new Promise((resolve) => setTimeout(resolve));

describe('UnsavedRulesGuard', () => {
  it('lets navigation through without rule changes', () => {
    const { go, confirmDiscard } = setup({ rules: false });

    expect(go(elsewhere).defaultPrevented).toBe(false);
    expect(confirmDiscard).not.toHaveBeenCalled();
  });

  it('stops navigation and asks once when only rules changed', () => {
    const { go, confirmDiscard } = setup();

    expect(go(elsewhere).defaultPrevented).toBe(true);
    expect(go(elsewhere).defaultPrevented).toBe(true);
    expect(confirmDiscard).toHaveBeenCalledTimes(1);
  });

  it('navigates on after confirming, without asking again', async () => {
    const { go, confirm, arrived, confirmDiscard } = setup();
    go(elsewhere);

    confirm();
    await settled();

    expect(arrived.mock.calls).toEqual([[elsewhere]]);
    expect(confirmDiscard).toHaveBeenCalledTimes(1);
  });

  it('stays after cancelling and asks again the next time', async () => {
    const { go, cancel, navigate, confirmDiscard } = setup();
    go(elsewhere);

    cancel();
    await settled();

    expect(navigate).not.toHaveBeenCalled();
    expect(go(elsewhere).defaultPrevented).toBe(true);
    expect(confirmDiscard).toHaveBeenCalledTimes(2);
  });

  it('guards again after a reset', async () => {
    const { guard, go, confirm } = setup();
    go(elsewhere);
    confirm();
    await settled();

    guard.reset();

    expect(go(elsewhere).defaultPrevented).toBe(true);
  });

  it('leaves the question to Umbraco when its own data changed too', () => {
    const { go, confirmDiscard } = setup({ umbraco: true });

    expect(go(elsewhere).defaultPrevented).toBe(false);
    expect(confirmDiscard).not.toHaveBeenCalled();
  });

  it('does not ask when another guard already stopped the navigation', () => {
    const { target, confirmDiscard } = setup();
    const event = new CustomEvent('willchangestate', { cancelable: true, detail: { url: elsewhere } });
    event.preventDefault();

    target.dispatchEvent(event);

    expect(confirmDiscard).not.toHaveBeenCalled();
  });

  it.each([
    `/umbraco/section/settings/workspace/document-type/${ownPath}/view/rules`,
    '/umbraco/section/settings/workspace/document-type/create/parent/view/design',
    new URL(`https://site.example/${ownPath}`),
    null,
  ])('does not guard %s', (url) => {
    const { go, confirmDiscard } = setup();

    expect(go(url).defaultPrevented).toBe(false);
    expect(confirmDiscard).not.toHaveBeenCalled();
  });

  it('stops listening after destroy', () => {
    const { guard, go, confirmDiscard } = setup();

    guard.destroy();

    expect(go(elsewhere).defaultPrevented).toBe(false);
    expect(confirmDiscard).not.toHaveBeenCalled();
  });

  it('does not navigate when the workspace was destroyed while asking', async () => {
    const { guard, go, confirm, navigate } = setup();
    go(elsewhere);

    guard.destroy();
    confirm();
    await settled();

    expect(navigate).not.toHaveBeenCalled();
  });
});
