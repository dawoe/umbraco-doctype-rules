// TEST ONLY. Part of the test site for the E2E tests; never shipped in the Doctype Rules package.
// Plain JavaScript without a build step. It reaches the package's contexts by their alias strings, as another package
// would, and keeps its value in the member `e2eMarker`, which the server does not know.
import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';
import { UmbElementMixin } from '@umbraco-cms/backoffice/element-api';

const RULES_CONTEXT = 'DocTypeRules.WorkspaceContext';
const EFFECTIVE_RULES_CONTEXT = 'DocTypeRules.EffectiveRulesContext';

/** A text input bound to `e2eMarker` of one section of the rules draft. */
class MarkerElement extends UmbElementMixin(HTMLElement) {
    rules;
    box = document.createElement('uui-box');
    input = document.createElement('input');

    constructor(testId, label) {
        super();

        this.input.setAttribute('data-mark', testId);
        this.input.setAttribute('aria-label', label);
        this.input.addEventListener('input', () => this.write(this.input.value || undefined));
        // A box with a headline, like a rule set of the package, so that nobody takes it for one.
        this.box.setAttribute('headline', 'E2E marker (test site only)');
        this.box.append(this.input);
        this.attachShadow({ mode: 'open' }).append(this.box);

        this.consumeContext(RULES_CONTEXT, (rules) => {
            this.rules = rules;
            this.refresh();
        });
    }

    refresh() {
        if (this.rules) {
            this.input.value = this.read()?.e2eMarker ?? '';
        }
    }
}

class DocumentMarkerElement extends MarkerElement {
    constructor() {
        super('dtr-e2e-document-marker', 'E2E document marker');

        // The rules can change after the control is shown, for example when they are saved elsewhere.
        this.consumeContext(RULES_CONTEXT, (rules) => {
            this.observe(rules?.document, () => this.refresh(), 'observeDocument');
        });
    }

    read() {
        return this.rules.getDocument();
    }

    write(e2eMarker) {
        this.rules?.setDocument({ e2eMarker });
    }
}

class PropertyMarkerElement extends MarkerElement {
    #unique;
    propertyAlias = '';

    constructor() {
        super('dtr-e2e-property-marker', 'E2E property marker');

        // The package's text for a control that a mandatory property cannot have. The Rules view defines the element.
        this.box.append(document.createElement('doc-type-rules-not-available'));
    }

    get propertyUnique() {
        return this.#unique;
    }

    set propertyUnique(unique) {
        if (unique !== this.#unique) {
            this.#unique = unique;
            this.refresh();
        }
    }

    read() {
        return this.#unique ? this.rules.getProperty(this.#unique) : undefined;
    }

    write(e2eMarker) {
        if (this.#unique) {
            this.rules?.setProperty(this.#unique, this.propertyAlias ?? '', { e2eMarker });
        }
    }
}

customElements.define('dtr-e2e-document-marker', DocumentMarkerElement);
customElements.define('dtr-e2e-property-marker', PropertyMarkerElement);

/** Writes the effective rules of the open document into a hidden element, for the tests to read. */
class EffectiveRulesProbe extends UmbControllerBase {
    #output = document.createElement('output');
    #unregister;

    constructor(host) {
        super(host);

        this.#output.setAttribute('data-mark', 'dtr-e2e-effective');
        this.#output.hidden = true;
        document.body.append(this.#output);

        this.consumeContext(EFFECTIVE_RULES_CONTEXT, (context) => {
            this.#unregister?.();
            // Runs several times per document, also with undefined: each call replaces what the last one wrote.
            this.#unregister = context?.onApply((rules) => {
                this.#output.textContent = rules ? JSON.stringify(rules) : '';
            });
        });
    }

    destroy() {
        this.#unregister?.();
        this.#unregister = undefined;
        this.#output.remove();
        super.destroy();
    }
}

export { EffectiveRulesProbe as api };
