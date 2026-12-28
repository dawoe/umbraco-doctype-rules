import { manifests as creationManifests } from './creation/manifests.js';
import { manifests as displayManifests } from './display/manifests.js';
import { manifests as effectiveManifests } from './effective/manifests.js';
import { manifests as groupManifests } from './groups/manifests.js';
import { manifests as iconManifests } from './icons/manifests.js';
import { manifests as localizationManifests } from './localization/manifests.js';
import { manifests as mandatoryWhenManifests } from './mandatory-when/manifests.js';
import { manifests as protectionManifests } from './protection/manifests.js';
import { manifests as rulesManifests } from './rules/manifests.js';
import { manifests as showWhenManifests } from './show-when/manifests.js';

export const manifests: Array<UmbExtensionManifest> = [...localizationManifests, ...iconManifests, ...rulesManifests, ...effectiveManifests, ...protectionManifests, ...displayManifests, ...creationManifests, ...groupManifests, ...showWhenManifests, ...mandatoryWhenManifests];
