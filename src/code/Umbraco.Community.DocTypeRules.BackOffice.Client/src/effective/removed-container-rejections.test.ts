import { describe, expect, it, vi } from 'vitest';
import { handleRemovedContainerRejections, markContainerRemoved } from './removed-container-rejections.js';

const message = (id: string) => `Could not find the declared container of id "${id}" for property with alias: "x"`;

/** A window that delivers rejections to the listeners it got. */
const setup = () => {
  const listeners: Array<(event: unknown) => void> = [];
  const target = {
    addEventListener: vi.fn((type: string, listener: (event: unknown) => void) => {
      expect(type).toBe('unhandledrejection');
      listeners.push(listener);
    }),
  };
  handleRemovedContainerRejections(target as never);

  return {
    target,
    isHandled: (reason: unknown) => {
      const preventDefault = vi.fn();
      listeners.forEach((listener) => listener({ reason, preventDefault }));
      return preventDefault.mock.calls.length > 0;
    },
  };
};

describe('removed container rejections', () => {
  it("handles Umbraco's error about a container that was removed", () => {
    const { isHandled } = setup();
    markContainerRemoved('removed');

    expect(isHandled(new Error(message('removed')))).toBe(true);
  });

  it('leaves the same error about another container alone', () => {
    const { isHandled } = setup();
    markContainerRemoved('removed');

    expect(isHandled(new Error(message('other')))).toBe(false);
  });

  it.each([
    ['another error', new Error('Failed to fetch')],
    ['an error that only contains the message', new Error(`Wrapped: ${message('removed')}`)],
    ['a text', message('removed')],
    ['nothing', undefined],
  ])('leaves %s alone', (_, reason) => {
    const { isHandled } = setup();
    markContainerRemoved('removed');

    expect(isHandled(reason)).toBe(false);
  });

  it('adds one listener when it is installed twice', () => {
    const { target } = setup();

    handleRemovedContainerRejections(target as never);

    expect(target.addEventListener).toHaveBeenCalledTimes(1);
  });
});
