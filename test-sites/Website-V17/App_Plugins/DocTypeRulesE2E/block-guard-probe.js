// TEST ONLY. Part of the test site for the E2E tests; never shipped in the Doctype Rules package.
import { UMB_BLOCK_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/block';
import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';

const EVENT = 'dtr-e2e-block-guard';
const RULE = 'DocTypeRules.E2E.BlockGuard';

/**
 * Switches a "not permitted" rule for one property of the open block on and off when a test asks for it, and writes
 * what the guard holds afterwards into a hidden element.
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

        this.consumeContext(UMB_BLOCK_WORKSPACE_CONTEXT, (workspace) => {
            this.#workspace = workspace;
        });
    }

    #onSwitch = ({ detail: { alias, denied } }) => {
        const { structure, propertyViewGuard } = this.#workspace.content;
        const property = structure
            .getContentTypes()
            .flatMap((contentType) => contentType.properties)
            .find((candidate) => candidate.alias === alias);

        if (denied) {
            propertyViewGuard.addRule({ unique: RULE, permitted: false, propertyType: { unique: property.unique } });
        } else {
            propertyViewGuard.removeRule(RULE);
        }

        const isDenied = propertyViewGuard
            .getRules()
            .some((rule) => rule.permitted === false && rule.propertyType?.unique === property.unique);
        this.#output.textContent = isDenied ? 'denied' : 'permitted';
    };

    destroy() {
        document.removeEventListener(EVENT, this.#onSwitch);
        this.#output.remove();
        super.destroy();
    }
}

export { BlockGuardProbe as api };
