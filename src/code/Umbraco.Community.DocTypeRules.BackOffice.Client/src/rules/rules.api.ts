import type {
  EffectiveRulesResponseModel,
  ProtectedTypesResponseModel,
  RulesResponseModel,
  UpdateRulesRequestModel,
  UserGroupsResponseModel,
} from '../api/index.js';
import type { EffectiveRules, LoadResult, ProtectedTypes, RuleSet, SaveResult } from './types.js';

// Pure mapping of the rules requests. No backoffice runtime imports, so it runs in Vitest; callers pass the real
// request (the generated client through Umbraco's tryExecute) as `send`.

/** What a request returns, as Umbraco's `tryExecute` hands it back (`error` is an `UmbApiError` for API errors). */
export interface RulesApiResponse<T> {
  data?: T;
  error?: unknown;
}

export type LoadRulesSend = (unique: string) => Promise<RulesApiResponse<RulesResponseModel>>;

export type SaveRulesSend = (unique: string, body: UpdateRulesRequestModel) => Promise<RulesApiResponse<RulesResponseModel>>;

export type LoadEffectiveRulesSend = (uniques: string[]) => Promise<RulesApiResponse<EffectiveRulesResponseModel>>;

export type LoadProtectedTypesSend = () => Promise<RulesApiResponse<ProtectedTypesResponseModel>>;

export type LoadUserGroupsSend = () => Promise<RulesApiResponse<UserGroupsResponseModel>>;

export type UserGroup = { alias: string; name: string };

/** The most keys the effective rules endpoint accepts in one request. */
export const EFFECTIVE_RULES_BATCH_SIZE = 40;

/** Loads the rules of a document type. It never throws. */
export async function loadRules(send: LoadRulesSend, unique: string): Promise<LoadResult> {
  const { data, error } = await answerOf(() => send(unique));

  if (!error && data) {
    return { kind: 'loaded', rules: data.rules as RuleSet, warnings: data.warnings };
  }

  return statusOf(error) === 404 ? { kind: 'notFound' } : { kind: 'error', message: messageOf(error) };
}

/** Replaces the rules of a document type and returns the stored set. It never throws. */
export async function saveRules(send: SaveRulesSend, unique: string, rules: RuleSet): Promise<SaveResult> {
  const { data, error } = await answerOf(() => send(unique, { rules }));

  if (!error && data) {
    return { kind: 'saved', rules: data.rules as RuleSet, warnings: data.warnings };
  }

  switch (statusOf(error)) {
    case 400:
      return { kind: 'invalid', message: messageOf(error) };
    case 404:
      return { kind: 'notFound' };
    default:
      return { kind: 'error', message: messageOf(error) };
  }
}

/**
 * Loads the effective rules of the given document types, in as many requests as the batch size needs. Returns
 * `undefined` when any request fails, so that a partial answer is never taken as complete. It never throws.
 */
export async function loadEffectiveRules(send: LoadEffectiveRulesSend, uniques: string[]): Promise<EffectiveRules[] | undefined> {
  const items: EffectiveRules[] = [];

  for (let start = 0; start < uniques.length; start += EFFECTIVE_RULES_BATCH_SIZE) {
    const { data, error } = await answerOf(() => send(uniques.slice(start, start + EFFECTIVE_RULES_BATCH_SIZE)));

    if (error || !data) {
      return undefined;
    }

    items.push(...data.items);
  }

  return items;
}

/** Loads which document types have a protection rule. Returns `undefined` when that fails. It never throws. */
export async function loadProtectedTypes(send: LoadProtectedTypesSend): Promise<ProtectedTypes | undefined> {
  const { data, error } = await answerOf(send);

  return error || !data
    ? undefined
    : { preventUnpublish: new Set(data.preventUnpublish), preventDelete: new Set(data.preventDelete) };
}

/** Loads the user groups a rule can name. Returns `undefined` when that fails. It never throws. */
export async function loadUserGroups(send: LoadUserGroupsSend): Promise<UserGroup[] | undefined> {
  const { data, error } = await answerOf(send);

  return error || !data ? undefined : data.items;
}

/** A rejected request (for example a network failure) becomes an answer with an error. */
async function answerOf<T>(request: () => Promise<RulesApiResponse<T>>): Promise<RulesApiResponse<T>> {
  try {
    return await request();
  } catch (error) {
    return { error };
  }
}

function statusOf(error: unknown): unknown {
  return (error as { status?: unknown } | undefined)?.status;
}

/** The server's reason when it gave one (also in a raw problem details body), otherwise the error's own message. */
function messageOf(error: unknown): string {
  const { problemDetails, detail, message } = (error ?? {}) as {
    problemDetails?: { detail?: unknown };
    detail?: unknown;
    message?: unknown;
  };

  return [problemDetails?.detail, detail, message].find((text): text is string => typeof text === 'string' && text !== '') ?? 'Request failed';
}
