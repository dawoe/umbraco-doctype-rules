import { describe, expect, it } from 'vitest';
import { DOCTYPE_RULES_ICON } from './icon-names.js';
import icons from './icons.js';
import { manifests } from './manifests.js';
import { manifests as rulesManifests } from '../rules/manifests.js';

describe('icons', () => {
  it('registers the icons of the package', () => {
    expect(manifests).toMatchObject([{ type: 'icons', alias: 'DocTypeRules.Icons' }]);
  });

  it('offers the rules icon as a line icon that takes the colour of its surroundings', async () => {
    const icon = icons.find((entry) => entry.name === DOCTYPE_RULES_ICON);
    const svg = (await icon!.path()).default;

    expect(svg).toMatch(/^<svg [^>]*viewBox="0 0 24 24"/);
    expect(svg).toContain('stroke="currentColor"');
    expect(svg).not.toMatch(/#[0-9a-f]{3,6}/i);
  });

  it('is the icon of both Rules views', () => {
    const views = rulesManifests.filter((manifest) => manifest.type === 'workspaceView');

    expect(views).toHaveLength(2);
    for (const view of views) {
      expect(view).toMatchObject({ meta: { icon: DOCTYPE_RULES_ICON } });
    }
  });
});
