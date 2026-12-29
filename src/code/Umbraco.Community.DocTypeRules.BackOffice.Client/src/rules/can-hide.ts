// The client's copy of `HideEligibility` on the server, for the controls: a mandatory property stays visible, as
// Umbraco does not publish a page while it is empty. One with a "mandatory when" rule can be hidden by "show only when",
// but not for a user group.

type PropertyType = { validation: { mandatory: boolean } };

/** Whether a rule that looks only at what Umbraco makes mandatory can hide the property. */
export function canHide(propertyType: PropertyType): boolean {
  return !propertyType.validation.mandatory;
}

/** Whether the rules of a property have a "mandatory when" rule, also one that cannot be used now. */
export function hasMandatoryWhen(section: Record<string, unknown> | undefined): boolean {
  return Array.isArray(section?.mandatoryWhen) && section.mandatoryWhen.length > 0;
}

/** Whether the property can be hidden for a user group. */
export function canHideForGroups(propertyType: PropertyType, section: Record<string, unknown> | undefined): boolean {
  return canHide(propertyType) && !hasMandatoryWhen(section);
}

/** What keeps a tab or group from being hidden: a mandatory property in it, or one with a "mandatory when" rule. */
export type ContainerHideBlock = 'mandatory' | 'mandatoryWhen' | undefined;

type ContentType = {
  containers: Array<{ id: string; parent: { id: string } | null }>;
  properties: Array<PropertyType & { unique: string; container?: { id: string } | null }>;
};

/**
 * Why the tab or group cannot be hidden for a user group; `undefined` when it can. Every property in it counts, those in
 * the groups of a tab included, but only the containers and properties of the one content type. `sectionOf` gives the
 * rules of a property.
 */
export function containerHideBlock(
  containerId: string,
  contentType: ContentType,
  sectionOf: (propertyUnique: string) => Record<string, unknown> | undefined,
): ContainerHideBlock {
  const ids = new Set(
    contentType.containers
      .filter((container) => container.id === containerId || container.parent?.id === containerId)
      .map((container) => container.id),
  );
  const properties = contentType.properties.filter((property) => property.container && ids.has(property.container.id));

  if (properties.every((property) => canHideForGroups(property, sectionOf(property.unique)))) {
    return undefined;
  }

  return properties.every(canHide) ? 'mandatoryWhen' : 'mandatory';
}

/** Whether the tab or group can be hidden for a user group. */
export function canHideContainer(
  containerId: string,
  contentType: ContentType,
  sectionOf: (propertyUnique: string) => Record<string, unknown> | undefined,
): boolean {
  return containerHideBlock(containerId, contentType, sectionOf) === undefined;
}
