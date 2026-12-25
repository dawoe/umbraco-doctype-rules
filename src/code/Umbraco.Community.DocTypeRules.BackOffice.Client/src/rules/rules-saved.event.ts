/**
 * Tells other open workspaces that the rules of a document type were stored. Umbraco's own updated event is too early
 * for that: it is dispatched before the rules are sent.
 */
export class RulesSavedEvent extends Event {
  static readonly TYPE = 'doc-type-rules-saved';

  readonly unique: string;
  /** The context that saved them. */
  readonly source: unknown;

  constructor(unique: string, source: unknown) {
    super(RulesSavedEvent.TYPE);
    this.unique = unique;
    this.source = source;
  }
}
