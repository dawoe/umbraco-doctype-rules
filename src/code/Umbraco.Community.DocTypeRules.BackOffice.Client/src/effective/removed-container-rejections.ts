/** What Umbraco's `content-validation-to-hints.manager.ts` throws in a promise that nothing waits for. */
const MISSING_CONTAINER = /^Could not find the declared container of id "([^"]*)" for property with alias: "[^"]*"$/;

const removedContainers = new Set<string>();
const handledTargets = new WeakSet<object>();

/** From now on Umbraco's error about a property in this container is not reported as an unhandled rejection. */
export function markContainerRemoved(containerId: string): void {
  removedContainers.add(containerId);
}

/**
 * A property in a removed tab or group that fails validation makes Umbraco look for that tab or group and throw. This
 * marks exactly that error as handled, and only for what `markContainerRemoved` was told. Installs one listener.
 */
export function handleRemovedContainerRejections(target: Pick<Window, 'addEventListener'> = window): void {
  if (handledTargets.has(target)) {
    return;
  }

  handledTargets.add(target);
  target.addEventListener('unhandledrejection', (event) => {
    const containerId = event.reason instanceof Error ? MISSING_CONTAINER.exec(event.reason.message)?.[1] : undefined;

    if (containerId !== undefined && removedContainers.has(containerId)) {
      event.preventDefault();
    }
  });
}
