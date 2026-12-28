import { UMB_CONTENT_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/content-type';
import { UmbDataTypeDetailRepository, type UmbDataTypeDetailModel } from '@umbraco-cms/backoffice/data-type';
import {
  css,
  customElement,
  html,
  nothing,
  property,
  repeat,
  state,
  type PropertyValues,
} from '@umbraco-cms/backoffice/external/lit';
import type { UUIInputEvent, UUISelectEvent } from '@umbraco-cms/backoffice/external/uui';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/property-type';
import { triggerKindOf, type TriggerKind } from '../conditions/trigger-kinds.js';
import type { DocTypeRulesPropertyEditorElement } from '../rules/extension-types.js';
import { observePropertyMandatory } from '../rules/property-mandatory.js';
import { UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT } from '../rules/rules-workspace.context-token.js';
import '../rules/views/not-available.element.js';
import {
  chooseComparison,
  chooseTrigger,
  choiceOf,
  comparisonChoices,
  completeCondition,
  fitToKind,
  fitToTrigger,
  incompleteHint,
  isStale,
  optionsOf,
  readShowWhen,
  shownChoices,
  triggerCandidates,
  triggerProperties,
  valueInputOf,
  variationOn,
  writeShowWhen,
  type ConditionDraft,
  type StoredCondition,
  type TriggerProperty,
} from './show-when-control.js';

// uui-select keeps the empty value for its placeholder, so "no trigger" needs a value of its own.
const NONE = 'none';

type Variation = Pick<TriggerProperty, 'variesByCulture' | 'variesBySegment'>;

/**
 * "Show only when" in the property settings: the property on which this one depends, and the value it must have. A
 * condition that is not complete stays in this element; the rules keep what they had.
 */
@customElement('doc-type-rules-show-when-editor')
export class DocTypeRulesShowWhenEditorElement extends UmbLitElement implements DocTypeRulesPropertyEditorElement {
  #context?: typeof UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT.TYPE;
  #dataTypeRepository = new UmbDataTypeDetailRepository(this);
  #loading = new Set<string>();
  /** Another trigger was chosen, and its kind is not known yet. */
  #triggerChanged = false;

  @property()
  propertyUnique?: string;

  @property()
  propertyAlias?: string;

  /** `undefined` while the property settings load. */
  @state()
  private _mandatory?: boolean;

  @state()
  private _variation?: Variation;

  /** How the document type varies. */
  @state()
  private _owner?: Variation;

  /** `undefined` while the document type loads. */
  @state()
  private _properties?: TriggerProperty[];

  @state()
  private _dataTypes: ReadonlyMap<string, UmbDataTypeDetailModel> = new Map();

  @state()
  private _stored?: StoredCondition;

  @state()
  private _draft?: ConditionDraft;

  constructor() {
    super();

    this.consumeContext(UMB_DOCTYPE_RULES_WORKSPACE_CONTEXT, (context) => {
      this.#context = context;
      this.#read();
    }).passContextAliasMatches();

    this.consumeContext(UMB_PROPERTY_TYPE_WORKSPACE_CONTEXT, (context) => {
      this.observe(context?.data, (data) => (this._variation = data), 'observeData');
      this.observe(
        context && observePropertyMandatory(context),
        (mandatory) => (this._mandatory = mandatory),
        'observeMandatory',
      );
    });

    this.consumeContext(UMB_CONTENT_TYPE_WORKSPACE_CONTEXT, (context) => {
      this.observe(
        context?.structure.contentTypes,
        (contentTypes) => {
          this._owner = context?.structure.getOwnerContentType();
          this._properties = contentTypes?.length ? triggerProperties(contentTypes, this._owner) : undefined;
          this.#resolveTrigger();
        },
        'observeContentTypes',
      );
    }).passContextAliasMatches();
  }

  protected override willUpdate(changed: PropertyValues): void {
    super.willUpdate(changed);

    if (changed.has('propertyUnique')) {
      this.#read();
    }
  }

  /** Takes the condition from the rules. */
  #read(): void {
    this._stored = this.propertyUnique ? readShowWhen(this.#context?.getProperty(this.propertyUnique) ?? {}) : undefined;
    this._draft = this._stored;
    this.#triggerChanged = false;
    this.#resolveTrigger();
  }

  #write(condition: StoredCondition | undefined): void {
    if (!this.#context || !this.propertyUnique || this._mandatory !== false) {
      return;
    }

    this.#context.setProperty(this.propertyUnique, this.propertyAlias ?? '', writeShowWhen(condition));
    this._stored = readShowWhen(this.#context.getProperty(this.propertyUnique));
  }

  #writeWhenComplete(): void {
    const condition = completeCondition(this._draft);

    if (condition) {
      this.#write(condition);
    }
  }

  #dataTypeOf(trigger: string | undefined): UmbDataTypeDetailModel | undefined {
    const unique = this.#propertyOf(trigger)?.dataTypeUnique;

    return unique ? this._dataTypes.get(unique) : undefined;
  }

  #propertyOf(trigger: string | undefined): TriggerProperty | undefined {
    return this._properties?.find(({ unique }) => unique === trigger);
  }

  /** Gives the draft the kind of its trigger, now or when the data type has been loaded. */
  #resolveTrigger(): void {
    const dataType = this.#dataTypeOf(this._draft?.trigger);

    if (!this._draft || !dataType) {
      void this.#loadDataType(this.#propertyOf(this._draft?.trigger)?.dataTypeUnique);
      return;
    }

    const kind = triggerKindOf(dataType.editorAlias);
    this._draft = this.#triggerChanged
      ? fitToTrigger(this._draft, kind, dataType.values)
      : fitToKind(this._draft, kind);

    if (this.#triggerChanged) {
      this.#triggerChanged = false;

      // After the property settings closed, a write would bring back what closing discarded.
      if (this.isConnected) {
        this.#writeWhenComplete();
      }
    }
  }

  async #loadDataType(unique: string | undefined): Promise<void> {
    if (!unique || this.#loading.has(unique)) {
      return;
    }

    this.#loading.add(unique);
    // Umbraco shows the error. Choosing the trigger again tries again.
    const { data } = await this.#dataTypeRepository.requestByUnique(unique);
    this.#loading.delete(unique);

    if (data) {
      this._dataTypes = new Map(this._dataTypes).set(unique, data);
      this.#resolveTrigger();
    }
  }

  #remove(): void {
    this._draft = undefined;
    this.#triggerChanged = false;

    if (this._stored) {
      this.#write(undefined);
    }
  }

  #onTriggerChange(event: UUISelectEvent): void {
    const trigger = event.target.value as string;

    if (trigger === NONE) {
      this.#remove();
      return;
    }

    this._draft = chooseTrigger(this._draft, trigger);
    this.#triggerChanged = true;
    this.#resolveTrigger();
  }

  #onComparisonChange(kind: TriggerKind, event: UUISelectEvent): void {
    const choice = comparisonChoices(kind).find(({ key }) => key === event.target.value);

    if (this._draft && choice) {
      this._draft = chooseComparison(this._draft, choice);
      this.#writeWhenComplete();
    }
  }

  #onValueChange(event: UUISelectEvent | UUIInputEvent): void {
    if (this._draft) {
      this._draft = { ...this._draft, value: event.target.value as string };
      this.#writeWhenComplete();
    }
  }

  #labelOf({ name, alias }: TriggerProperty): string {
    return `${this.localize.string(name)} (${alias})`;
  }

  #renderTrigger(candidates: TriggerProperty[], available: boolean) {
    const label = this.localize.term('docTypeRules_showWhenProperty');
    const trigger = this._draft?.trigger;
    const known = this.#propertyOf(trigger);
    const options = [
      { value: NONE, name: this.localize.term('docTypeRules_showWhenNone') },
      ...candidates.map((candidate) => ({ value: candidate.unique, name: this.#labelOf(candidate) })),
      ...(trigger && !available
        ? [
            {
              value: trigger,
              name: this.localize.term('docTypeRules_showWhenNotAvailable', known ? this.#labelOf(known) : trigger),
            },
          ]
        : []),
    ].map((option) => ({ ...option, selected: option.value === (trigger ?? NONE) }));

    return html`<umb-property-layout
      label=${label}
      description=${this.localize.term('docTypeRules_showWhenDescription')}>
      <uui-select
        slot="editor"
        data-mark="dtr-show-when-trigger"
        label=${label}
        .options=${options}
        @change=${this.#onTriggerChange}></uui-select>
    </umb-property-layout>`;
  }

  #renderComparison(draft: ConditionDraft, kind: TriggerKind | undefined, disabled: boolean) {
    const label = this.localize.term('docTypeRules_showWhenIs');
    const selected = (kind && choiceOf(kind, draft)?.key) ?? draft.comparison;
    const options = shownChoices(kind, draft).map((choice) => ({
      value: choice.key,
      name: choice.missing
        ? this.localize.term('docTypeRules_showWhenNotAvailable', this.localize.term(choice.label))
        : this.localize.term(choice.label),
      selected: choice.key === selected,
    }));

    return html`<umb-property-layout label=${label}>
      <uui-select
        slot="editor"
        data-mark="dtr-show-when-comparison"
        label=${label}
        ?disabled=${disabled}
        .options=${options}
        @change=${(event: UUISelectEvent) => kind && this.#onComparisonChange(kind, event)}></uui-select>
    </umb-property-layout>`;
  }

  #renderValue(draft: ConditionDraft, kind: TriggerKind | undefined, disabled: boolean) {
    const input = kind && draft.comparison && choiceOf(kind, draft) ? valueInputOf(kind, draft.comparison) : 'none';
    // While the kind is loading the row stays, disabled, when there is a value to show.
    if (input === 'none' && (kind || !draft.value)) {
      return nothing;
    }

    const label = this.localize.term('docTypeRules_showWhenValue');
    const options = input === 'options' ? optionsOf(this.#dataTypeOf(draft.trigger)?.values, draft.value) : [];

    return html`<umb-property-layout label=${label}>
      ${options.length
        ? html`<uui-select
            slot="editor"
            data-mark="dtr-show-when-value"
            label=${label}
            ?disabled=${disabled}
            .options=${options.map((option) => ({
              value: option.value,
              name: option.missing
                ? this.localize.term('docTypeRules_showWhenNoLongerOption', option.label)
                : option.label,
              selected: option.value === draft.value,
            }))}
            @change=${this.#onValueChange}></uui-select>`
        : html`<uui-input
            slot="editor"
            data-mark="dtr-show-when-value"
            label=${label}
            type=${input === 'number' ? 'number' : 'text'}
            .step=${input === 'number' ? 'any' : undefined}
            ?disabled=${disabled}
            .value=${draft.value ?? ''}
            @change=${this.#onValueChange}></uui-input>`}
    </umb-property-layout>`;
  }

  #renderCondition() {
    if (this._mandatory) {
      return html`<doc-type-rules-not-available></doc-type-rules-not-available>`;
    }

    if (this._mandatory === undefined || !this._properties || !this._variation || !this.propertyUnique) {
      return nothing;
    }

    const draft = this._draft;
    const candidates = triggerCandidates(
      { unique: this.propertyUnique, ...variationOn(this._owner, this._variation) },
      this._properties,
    );
    const available = candidates.some(({ unique }) => unique === draft?.trigger);
    const dataType = this.#dataTypeOf(draft?.trigger);
    const kind = dataType && triggerKindOf(dataType.editorAlias);
    const disabled = !kind || !available;

    const hint = incompleteHint(draft, this._stored, kind);

    // New elements for another trigger or kind: a native select that was used does not follow options that change under it.
    return html`${this.#renderTrigger(candidates, available)}
    ${repeat(
      draft ? [draft] : [],
      ({ trigger }) => `${trigger}|${kind}`,
      (item) => html`${this.#renderComparison(item, kind, disabled)} ${this.#renderValue(item, kind, disabled)}`,
    )}
    ${hint ? html`<p data-mark="dtr-show-when-incomplete">${this.localize.term(hint)}</p>` : nothing}
    ${isStale(draft, this._stored, kind)
      ? html`<p data-mark="dtr-show-when-stale">${this.localize.term('docTypeRules_showWhenStale')}</p>`
      : nothing}
    ${this._stored
      ? html`<uui-button
          data-mark="dtr-show-when-remove"
          look="secondary"
          label=${this.localize.term('docTypeRules_showWhenRemove')}
          @click=${this.#remove}></uui-button>`
      : nothing}`;
  }

  override render() {
    return html`<uui-box data-mark="dtr-show-when" headline=${this.localize.term('docTypeRules_showWhenHeadline')}>
      ${this.#renderCondition()}
    </uui-box>`;
  }

  static override styles = css`
    :host {
      display: block;
    }
  `;
}

export default DocTypeRulesShowWhenEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    'doc-type-rules-show-when-editor': DocTypeRulesShowWhenEditorElement;
  }
}
