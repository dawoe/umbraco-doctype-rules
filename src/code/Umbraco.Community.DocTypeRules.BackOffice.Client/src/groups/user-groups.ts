import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { loadUserGroups, type UserGroup } from '../rules/rules.api.js';

/** The user groups a rule can name. Callers share one request, and its answer is kept unless it failed. */
export class UserGroupsSource {
  #load: () => Promise<UserGroup[] | undefined>;
  #request?: Promise<UserGroup[] | undefined>;

  constructor(load: () => Promise<UserGroup[] | undefined>) {
    this.#load = load;
  }

  get(): Promise<UserGroup[] | undefined> {
    this.#request ??= this.#load().then((groups) => {
      if (!groups) {
        this.#request = undefined;
      }

      return groups;
    });

    return this.#request;
  }
}

let shared: UserGroupsSource | undefined;

/** The one source of the page. The host of the first caller makes the requests. */
export function sharedUserGroups(host: UmbControllerHost): UserGroupsSource {
  // Imported when first needed: the request modules do not load in Vitest, and this module is tested there.
  shared ??= new UserGroupsSource(async () => {
    const { createLoadUserGroups } = await import('../rules/rules.requests.js');

    return loadUserGroups(createLoadUserGroups(host));
  });

  return shared;
}
