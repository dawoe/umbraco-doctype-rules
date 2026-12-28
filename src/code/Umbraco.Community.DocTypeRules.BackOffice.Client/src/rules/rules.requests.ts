import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { umbHttpClient } from '@umbraco-cms/backoffice/http-client';
import { tryExecute } from '@umbraco-cms/backoffice/resources';
import { getEffectiveRules, getProtectedTypes, getRules, getUserGroups, updateRules } from '../api/index.js';
import type { LoadEffectiveRulesSend, LoadProtectedTypesSend, LoadRulesSend, LoadUserGroupsSend, SaveRulesSend } from './rules.api.js';

// The real requests. They go through Umbraco's own HTTP client, which carries the server URL, the authentication and
// the handling of an expired session. The callers show their own messages, so tryExecute shows none.

const client = umbHttpClient;

export const createLoadRules =
  (host: UmbControllerHost): LoadRulesSend =>
  (key) =>
    tryExecute(host, getRules({ client, throwOnError: true, path: { key } }), { disableNotifications: true });

export const createSaveRules =
  (host: UmbControllerHost): SaveRulesSend =>
  (key, body) =>
    tryExecute(host, updateRules({ client, throwOnError: true, path: { key }, body }), { disableNotifications: true });

export const createLoadEffectiveRules =
  (host: UmbControllerHost): LoadEffectiveRulesSend =>
  (uniques) =>
    tryExecute(host, getEffectiveRules({ client, throwOnError: true, query: { key: uniques } }), { disableNotifications: true });

export const createLoadProtectedTypes =
  (host: UmbControllerHost): LoadProtectedTypesSend =>
  () =>
    tryExecute(host, getProtectedTypes({ client, throwOnError: true }), { disableNotifications: true });

export const createLoadUserGroups =
  (host: UmbControllerHost): LoadUserGroupsSend =>
  () =>
    tryExecute(host, getUserGroups({ client, throwOnError: true }), { disableNotifications: true });
