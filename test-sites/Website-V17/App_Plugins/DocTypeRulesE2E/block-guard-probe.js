// TEST ONLY. Part of the test site for the E2E tests; never shipped in the Doctype Rules package.
import { UMB_BLOCK_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/block';
import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';

const EVENT = 'dtr-e2e-block-guard';
const CHANGE_EVENT = 'dtr-e2e-block-structure';
// Not `DocTypeRules.E2E.…`: those belong to the feature `E2E` of `hide-probe.js`, and the applier replaces them.
const RULE = 'E2E.BlockGuard';

/**
 * Switches a "not permitted" rule for one property of the open block on and off when a test asks for it, and writes
 * what the guard holds afterwards into a hidden element. A test that wants the rule there from the start puts the key
 * of the property in `window.dtrE2eDeniedProperty` before the page loads. It also changes the structure of the open
 * block, as a feature does that removes a tab or a group.
 */
class BlockGuardProbe extends UmbControllerBase {
    #workspace;
    #output = document.createElement('output');

    constructor(host) {
        super(host);

        this.#output.setAttribute('data-mark', EVENT);
        this.#output.hidden = true;
        document.body.append(this.#output);
        document.addEventListener(EVENT, this.#onSwitch);
        document.addEventListener(CHANGE_EVENT, this.#onChange);

        this.consumeContext(UMB_BLOCK_WORKSPACE_CONTEXT, (workspace) => {
            this.#workspace = workspace;

            if (workspace && window.dtrE2eDeniedProperty) {
                this.#deny(workspace.content.propertyViewGuard, window.dtrE2eDeniedProperty);
            }
        });
    }

    #deny(guard, unique) {
        guard.addRule({ unique: RULE, permitted: false, propertyType: { unique } });
    }

    #onSwitch = ({ detail: { part, alias, denied, through } }) => {
        // For `hide-probe.js`, which goes through the package's applier.
        if (through) {
            return;
        }

        const { structure, propertyViewGuard } = this.#workspace[part];
        const property = structure
            .getContentTypes()
            .flatMap((contentType) => contentType.properties)
            .find((candidate) => candidate.alias === alias);

        if (denied) {
            this.#deny(propertyViewGuard, property.unique);
        } else {
            propertyViewGuard.removeRule(RULE);
        }

        const isDenied = propertyViewGuard
            .getRules()
            .some((rule) => rule.permitted === false && rule.propertyType?.unique === property.unique);
        this.#output.textContent = isDenied ? 'denied' : 'permitted';
    };

    #onChange = () => {
        const { structure } = this.#workspace.content;
        const { unique, properties } = structure.getOwnerContentType();
        structure.updateProperty(unique, properties[0].unique, { description: 'Changed by the test' });
    };

    destroy() {
        document.removeEventListener(EVENT, this.#onSwitch);
        document.removeEventListener(CHANGE_EVENT, this.#onChange);
        this.#output.remove();
        super.destroy();
    }
}

/** Registers the class itself: a probe that has to be loaded first comes too late for a rule from the start. */
export const onInit = (_host, extensionRegistry) => {
    extensionRegistry.register({
        type: 'workspaceContext',
        alias: 'DocTypeRules.E2E.BlockGuardProbe',
        name: 'Doctype Rules E2E Block Guard Probe',
        api: BlockGuardProbe,
        conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: 'Umb.Workspace.Block' }],
    });
};
