import type { UserGroup } from '../rules/rules.api.js';

export type UserGroupOption = { alias: string; label: string; selected: boolean; unknown: boolean };

/** What a user switched in a picker. */
export type UserGroupChange = { alias: string; on: boolean };

// Aliases are compared ignoring case, as the server does.
const same = (a: string, b: string) => a.toLowerCase() === b.toLowerCase();

/** Every user group, followed by the stored aliases that no group has, so that an editor can see and clear them. */
export function userGroupOptions(
  groups: UserGroup[],
  value: string[],
  unknownLabel: (alias: string) => string = (alias) => `${alias} (unknown)`,
): UserGroupOption[] {
  const known = groups.map(({ alias, name }) => ({
    alias,
    label: name,
    selected: value.some((stored) => same(stored, alias)),
    unknown: false,
  }));

  const unknown = value
    .filter((stored) => !groups.some((group) => same(group.alias, stored)))
    .map((alias) => ({ alias, label: unknownLabel(alias), selected: true, unknown: true }));

  return [...known, ...unknown];
}

/** The stored value after an alias is switched on or off, `undefined` when no alias is left. */
export function toggleUserGroup(value: string[] = [], alias: string, on: boolean): string[] | undefined {
  const present = value.some((stored) => same(stored, alias));
  const next = on ? (present ? value : [...value, alias]) : value.filter((stored) => !same(stored, alias));

  return next.length > 0 ? next : undefined;
}
