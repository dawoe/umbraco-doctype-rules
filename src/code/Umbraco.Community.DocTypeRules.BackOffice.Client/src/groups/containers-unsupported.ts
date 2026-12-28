const KEY = 'DocTypeRules.containersUnsupported';

/** Calls `notify` once per browser session; a storage that cannot be used does not stop it. */
export function notifyContainersUnsupportedOnce(
  notify: () => void,
  storage?: Pick<Storage, 'getItem' | 'setItem'>,
): void {
  try {
    // Inside the `try`: reading `sessionStorage` itself can throw.
    const store = storage ?? sessionStorage;

    if (store.getItem(KEY)) {
      return;
    }

    store.setItem(KEY, 'true');
  } catch {
    // Told once too often is better than not at all.
  }

  notify();
}
