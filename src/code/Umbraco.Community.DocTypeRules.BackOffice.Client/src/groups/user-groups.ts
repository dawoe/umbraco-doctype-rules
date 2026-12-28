import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { loadUserGroups, type UserGroup } from '../rules/rules.api.js';

/** The user groups a rule can name. Callers share one request, and its answer is kept unless it failed. */
export class UserGroupsSource {
  #load: (host: UmbControllerHost) => Promise<UserGroup[] | undefined>;
  #request?: Promise<UserGroup[] | undefined>;

  constructor(load: (host: UmbControllerHost) => Promise<UserGroup[] | undefined>) {
    this.#load = load;
  }

  /** The user groups, `undefined` when they cannot be loaded. The host makes the request, if one is needed. */
  get(host: UmbControllerHost): Promise<UserGroup[] | undefined> {
    this.#request ??= this.#load(host)
      .catch(() => undefined)
      .then((groups) => {
        if (!groups) {
          this.#request = undefined;
        }

        return groups;
      });

    return this.#request;
  }
}

let shared: UserGroupsSource | undefined;

/** The one source of the page. */
export function sharedUserGroups(): UserGroupsSource {
  // Imported when first needed: the request modules do not load in Vitest, and this module is tested there.
  shared ??= new UserGroupsSource(async (host) => {
    const { createLoadUserGroups } = await import('../rules/rules.requests.js');

    return loadUserGroups(createLoadUserGroups(host));
  });

  return shared;
}
