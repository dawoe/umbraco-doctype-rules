// TEST ONLY. Part of the test site for the E2E tests; never shipped in the Doctype Rules package.
import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';

const EVENT = 'dtr-e2e-block-guard';
const FEATURE = 'E2E';

/**
 * A feature as the package will have them: it hides every property whose rules have the member `e2eHide`, through the
 * package's applier. It also hides one more property while a test asks for it, with the event of `block-guard-probe.js`
 * and `through: 'applier'`; that probe leaves such an event alone. It counts in `applied` where it did so.
 */
class HideProbe extends UmbControllerBase {
    /** The rules per target: a page has one target, a block has one for its content and one for its settings. */
    #rules = new Map();
    #denied = new Set();
    #unregister;

    constructor(host, contextAlias) {
        super(host);

        document.addEventListener(EVENT, this.#onSwitch);

        this.consumeContext(contextAlias, (context) => {
            this.#unregister?.();
            this.#rules.clear();
            this.#unregister = context?.onApply((rules, target) => {
                this.#rules.set(target, rules);
                this.#apply(target);
            });
        });
    }

    #apply(target) {
        const rules = this.#rules.get(target);
        const hidden = Object.entries(rules?.properties ?? {})
            .filter(([, members]) => members.e2eHide === true)
            .map(([propertyKey]) => propertyKey);
        const denied = rules ? this.#keysOf(target, this.#denied) : [];

        target.applier.set(
            FEATURE,
            [...new Set([...hidden, ...denied])].map((propertyKey) => ({ propertyKey, view: false })),
        );
    }

    #keysOf(target, aliases) {
        return target.structure
            .getContentTypes()
            .flatMap((contentType) => contentType.properties)
            .filter((property) => aliases.has(property.alias))
            .map((property) => property.unique);
    }

    #onSwitch = ({ detail }) => {
        if (detail.through !== 'applier') {
            return;
        }

        this.#denied[detail.denied ? 'add' : 'delete'](detail.alias);

        for (const target of this.#rules.keys()) {
            if (target.part === detail.part && this.#keysOf(target, new Set([detail.alias])).length > 0) {
                this.#apply(target);
                detail.applied++;
            }
        }
    };

    destroy() {
        document.removeEventListener(EVENT, this.#onSwitch);
        this.#unregister?.();
        this.#unregister = undefined;
        super.destroy();
    }
}

class DocumentHideProbe extends HideProbe {
    constructor(host) {
        super(host, 'DocTypeRules.EffectiveRulesContext');
    }
}

class BlockHideProbe extends HideProbe {
    constructor(host) {
        super(host, 'DocTypeRules.BlockRulesContext');
    }
}

/** A control for element types too. */
class ElementTypeControl extends HTMLElement {
    connectedCallback() {
        this.setAttribute('data-mark', 'dtr-e2e-element-type-control');
        this.textContent = 'E2E control for element types';
    }
}

const probe = (alias, api, workspace) => ({
    type: 'workspaceContext',
    alias: `DocTypeRules.E2E.HideProbe.${alias}`,
    name: `Doctype Rules E2E Hide Probe ${alias}`,
    // The class itself, as a feature must do: one that is loaded first registers late, and its properties flash.
    api,
    conditions: [{ alias: 'Umb.Condition.WorkspaceAlias', match: workspace }],
});

export const onInit = (_host, extensionRegistry) => {
    extensionRegistry.registerMany([
        probe('Document', DocumentHideProbe, 'Umb.Workspace.Document'),
        probe('Block', BlockHideProbe, 'Umb.Workspace.Block'),
    ]);

    // Only for a test that asks for it before the page loads: with such a control every element type has a Rules tab.
    if (window.dtrE2eElementTypeControl) {
        customElements.define('dtr-e2e-element-type-control', ElementTypeControl);
        extensionRegistry.register({
            type: 'docTypeRulesDocumentEditor',
            alias: 'DocTypeRules.E2E.ElementTypeControl',
            name: 'Doctype Rules E2E Element Type Control',
            elementName: 'dtr-e2e-element-type-control',
            meta: { forElementTypes: true },
        });
    }
};
