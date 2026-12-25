import { manifests as localizationManifests } from './localization/manifests.js';
import { manifests as rulesManifests } from './rules/manifests.js';

export const manifests: Array<UmbExtensionManifest> = [...localizationManifests, ...rulesManifests];
