import { describe, expect, it } from 'vitest';
import { containersList } from './containers-list.js';

const container = (id: string, type: 'Tab' | 'Group', sortOrder: number, parent?: string, name: string | null = id) => ({
  id,
  name,
  type,
  sortOrder,
  parent: parent ? { id: parent } : null,
});

const property = (containerId: string, mandatory = false) => ({ container: { id: containerId }, validation: { mandatory } });

describe('containersList', () => {
  it('lists the groups without a tab first, then each tab with its groups', () => {
    const list = containersList({
      containers: [
        container('tabB', 'Tab', 2),
        container('inA', 'Group', 0, 'tabA'),
        container('tabA', 'Tab', 1),
        container('root', 'Group', 5),
      ],
      properties: [],
    });

    expect(list.map(({ id, type, depth }) => [id, type, depth])).toEqual([
      ['root', 'Group', 0],
      ['tabA', 'Tab', 0],
      ['inA', 'Group', 1],
      ['tabB', 'Tab', 0],
    ]);
  });

  it('orders each level by sort order', () => {
    const list = containersList({
      containers: [
        container('root2', 'Group', 2),
        container('tab', 'Tab', 0),
        container('second', 'Group', 2, 'tab'),
        container('root1', 'Group', 1),
        container('first', 'Group', 1, 'tab'),
      ],
      properties: [],
    });

    expect(list.map(({ id }) => id)).toEqual(['root1', 'root2', 'tab', 'first', 'second']);
  });

  it('cannot hide a tab whose group holds a mandatory property, nor that group', () => {
    const list = containersList({
      containers: [container('tab', 'Tab', 0), container('group', 'Group', 0, 'tab'), container('other', 'Group', 1, 'tab')],
      properties: [property('group', true), property('other')],
    });

    expect(list.map(({ id, canHide }) => [id, canHide])).toEqual([
      ['tab', false],
      ['group', false],
      ['other', true],
    ]);
  });

  it('keeps a group whose tab is not one of the containers', () => {
    const list = containersList({ containers: [container('orphan', 'Group', 0, 'elsewhere')], properties: [] });

    expect(list).toMatchObject([{ id: 'orphan', depth: 0 }]);
  });

  it('gives an empty name to a container without one', () => {
    const list = containersList({ containers: [container('new', 'Group', 0, undefined, null)], properties: [] });

    expect(list).toMatchObject([{ name: '' }]);
  });

  it('is empty for a document type without tabs and groups', () => {
    expect(containersList({ containers: [], properties: [property('gone')] })).toEqual([]);
  });
});
