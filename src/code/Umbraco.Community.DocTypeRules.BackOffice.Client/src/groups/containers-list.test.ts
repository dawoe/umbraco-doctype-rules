import { describe, expect, it } from 'vitest';
import { containersList } from './containers-list.js';

const container = (id: string, type: 'Tab' | 'Group', sortOrder: number, parent?: string, name: string | null = id) => ({
  id,
  name,
  type,
  sortOrder,
  parent: parent ? { id: parent } : null,
});

const property = (containerId: string, mandatory = false) => ({
  unique: `in-${containerId}`,
  container: { id: containerId },
  validation: { mandatory },
});

const withoutRules = () => undefined;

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
    }, withoutRules);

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
    }, withoutRules);

    expect(list.map(({ id }) => id)).toEqual(['root1', 'root2', 'tab', 'first', 'second']);
  });

  it('cannot hide a tab whose group holds a mandatory property, nor that group', () => {
    const list = containersList({
      containers: [container('tab', 'Tab', 0), container('group', 'Group', 0, 'tab'), container('other', 'Group', 1, 'tab')],
      properties: [property('group', true), property('other')],
    }, withoutRules);

    expect(list.map(({ id, canHide }) => [id, canHide])).toEqual([
      ['tab', false],
      ['group', false],
      ['other', true],
    ]);
  });

  it('says per row why it cannot be hidden', () => {
    const list = containersList(
      {
        containers: [
          container('tab', 'Tab', 0),
          container('ruled', 'Group', 0, 'tab'),
          container('mandatory', 'Group', 1, 'tab'),
          container('free', 'Group', 2, 'tab'),
          container('tabTwo', 'Tab', 1),
          container('inTwo', 'Group', 0, 'tabTwo'),
        ],
        properties: [property('ruled'), property('mandatory', true), property('free'), property('inTwo')],
      },
      (unique) =>
        ['in-ruled', 'in-inTwo'].includes(unique) ? { mandatoryWhen: [{ trigger: 't', comparison: 'isEmpty' }] } : {},
    );

    expect(list.map(({ id, canHide, hideBlock }) => [id, canHide, hideBlock])).toEqual([
      ['tab', false, 'mandatory'],
      ['ruled', false, 'mandatoryWhen'],
      ['mandatory', false, 'mandatory'],
      ['free', true, undefined],
      ['tabTwo', false, 'mandatoryWhen'],
      ['inTwo', false, 'mandatoryWhen'],
    ]);
  });

  it('keeps a group whose tab is not one of the containers', () => {
    const list = containersList({ containers: [container('orphan', 'Group', 0, 'elsewhere')], properties: [] }, withoutRules);

    expect(list).toMatchObject([{ id: 'orphan', depth: 0 }]);
  });

  it('gives an empty name to a container without one', () => {
    const list = containersList({ containers: [container('new', 'Group', 0, undefined, null)], properties: [] }, withoutRules);

    expect(list).toMatchObject([{ name: '' }]);
  });

  it('is empty for a document type without tabs and groups', () => {
    expect(containersList({ containers: [], properties: [property('gone')] }, withoutRules)).toEqual([]);
  });
});
