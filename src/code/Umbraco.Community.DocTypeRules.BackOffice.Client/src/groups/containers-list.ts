import { containerHideBlock, type ContainerHideBlock } from '../rules/can-hide.js';

/** A tab or group as the "Tabs and groups" control shows it. */
export interface ContainerRow {
  id: string;
  /** Empty while it has no name. */
  name: string;
  type: 'Tab' | 'Group';
  depth: 0 | 1;
  canHide: boolean;
  /** Why it cannot be hidden; `undefined` when it can. */
  hideBlock: ContainerHideBlock;
}

interface Container {
  id: string;
  name?: string | null;
  type: 'Tab' | 'Group';
  parent: { id: string } | null;
  sortOrder: number;
}

/** A content type, as far as its tabs and groups need it. */
export interface ContainersOwner {
  containers: Container[];
  properties: Array<{ unique: string; container?: { id: string } | null; validation: { mandatory: boolean } }>;
}

/**
 * The tabs and groups of one content type: the groups without a tab first, then each tab followed by its groups, each
 * level by sort order. `sectionOf` gives the rules of a property.
 */
export function containersList(
  contentType: ContainersOwner,
  sectionOf: (propertyUnique: string) => Record<string, unknown> | undefined,
): ContainerRow[] {
  const containers = [...contentType.containers].sort((a, b) => a.sortOrder - b.sortOrder);
  const tabs = containers.filter((container) => container.type === 'Tab');
  const tabIds = new Set(tabs.map((tab) => tab.id));
  const groups = containers.filter((container) => container.type === 'Group');
  const row = (container: Container, depth: 0 | 1): ContainerRow => {
    const hideBlock = containerHideBlock(container.id, contentType, sectionOf);

    return {
      id: container.id,
      name: container.name ?? '',
      type: container.type,
      depth,
      canHide: !hideBlock,
      hideBlock,
    };
  };

  return [
    ...groups.filter((group) => !tabIds.has(group.parent?.id ?? '')).map((group) => row(group, 0)),
    ...tabs.flatMap((tab) => [
      row(tab, 0),
      ...groups.filter((group) => group.parent?.id === tab.id).map((group) => row(group, 1)),
    ]),
  ];
}
