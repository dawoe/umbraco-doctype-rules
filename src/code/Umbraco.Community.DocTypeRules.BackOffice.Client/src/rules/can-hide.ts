// The client's copy of `HideEligibility` on the server, for the controls: a mandatory property stays visible, as
// Umbraco does not publish a page while it is empty.

/** Whether a rule can hide the property. */
export function canHide(propertyType: { validation: { mandatory: boolean } }): boolean {
  return !propertyType.validation.mandatory;
}

/**
 * Whether a rule can hide the tab or group: only when every property in it can be hidden, those in the groups of a tab
 * included. Only the containers and properties of the one content type count.
 */
export function canHideContainer(
  containerId: string,
  contentType: {
    containers: Array<{ id: string; parent: { id: string } | null }>;
    properties: Array<{ container?: { id: string } | null; validation: { mandatory: boolean } }>;
  },
): boolean {
  const ids = new Set(
    contentType.containers
      .filter((container) => container.id === containerId || container.parent?.id === containerId)
      .map((container) => container.id),
  );

  return contentType.properties
    .filter((property) => property.container && ids.has(property.container.id))
    .every(canHide);
}
