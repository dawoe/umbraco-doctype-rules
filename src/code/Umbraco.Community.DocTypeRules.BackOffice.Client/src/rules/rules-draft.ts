import { propertyKeyReferences, type PropertyKeyReference } from './property-key-references.js';
import { emptyRuleSet, type RuleSet } from './types.js';

/** The rules of the document type itself, of one property or of one tab or group. */
export type RuleSection = Record<string, unknown>;

/** A property of the document type, as far as its rules need it. */
export interface RulesProperty {
  unique: string;
  alias: string;
}

/**
 * The edited rules of one document type, next to the rules as the server has them. Members and sections this version
 * does not know are kept. Everything handed out is a copy.
 */
export class RulesDraft {
  #baseline = emptyRuleSet();
  #current = emptyRuleSet();
  #onChange: () => void;
  #references: readonly PropertyKeyReference[];

  /** The properties whose rules were edited since the last load or save, in the order of their last edit. */
  #edited = new Map<string, string>();

  /**
   * The last alias of every property seen, with or without rules, so that a key stored in a rule can follow its
   * property. Kept on load: a property that is not saved yet stays unsaved. `rekey` forgets those that are gone.
   */
  #aliases = new Map<string, string>();

  /** The held properties, with what they had before their first edit; `undefined` as long as there was none. */
  #held = new Map<string, { section: RuleSection; alias?: string } | undefined>();

  constructor(onChange: () => void = () => {}, references: readonly PropertyKeyReference[] = propertyKeyReferences) {
    this.#onChange = onChange;
    this.#references = references;
  }

  /** Replaces the draft with the rules the server has. */
  load(rules: RuleSet): void {
    this.#baseline = structuredClone(rules);
    this.#current = structuredClone(rules);
    this.#edited.clear();
    for (const unique of this.#held.keys()) {
      this.#held.set(unique, undefined);
    }
    this.#onChange();
  }

  get(): RuleSet {
    return structuredClone(this.#current);
  }

  getDocument(): RuleSection {
    return structuredClone(this.#current.document);
  }

  /** Merges the members into the document rules; a member set to `undefined` is removed. */
  setDocument(partial: RuleSection): void {
    this.#update({ document: merge(this.#current.document, partial) });
  }

  /** Removes all document rules. */
  clearDocument(): void {
    this.#update({ document: {} });
  }

  /** The rules of a property, empty when it has none. */
  getProperty(unique: string): RuleSection {
    return structuredClone(this.#current.properties[unique] ?? {});
  }

  /**
   * Merges the members into the rules of a property; a member set to `undefined` is removed, and so is a section
   * without members. The alias finds the property back when the server gives it another key, see `rekey`.
   */
  setProperty(unique: string, alias: string, partial: RuleSection): void {
    if (this.#held.has(unique) && !this.#held.get(unique)) {
      this.#held.set(unique, { section: this.getProperty(unique), alias: this.#edited.get(unique) });
    }
    this.#edited.delete(unique);
    this.#edited.set(unique, alias);
    this.#aliases.set(unique, alias);
    this.#update({ properties: withSection(this.#current.properties, unique, partial) });
  }

  /** The rules of a tab or group, empty when it has none. */
  getContainer(unique: string): RuleSection {
    return structuredClone(this.#current.containers[unique] ?? {});
  }

  /** Merges the members into the rules of a tab or group, like `setProperty`. */
  setContainer(unique: string, partial: RuleSection): void {
    this.#update({ containers: withSection(this.#current.containers, unique, partial) });
  }

  /** Starts an edit of a property that can still be cancelled with `restoreProperty`. */
  holdProperty(unique: string): void {
    this.#held.set(unique, undefined);
  }

  /** Keeps what was edited since `holdProperty`. */
  releaseProperty(unique: string): void {
    this.#held.delete(unique);
  }

  /**
   * Takes back what was edited since `holdProperty`. Rules that came from the server in the meantime are not edits
   * and stay.
   */
  restoreProperty(unique: string): void {
    const before = this.#held.get(unique);
    this.#held.delete(unique);

    if (!before) {
      return;
    }

    if (before.alias === undefined) {
      this.#edited.delete(unique);
    } else {
      this.#edited.set(unique, before.alias);
    }

    this.#update({ properties: withoutEmpty({ ...this.#current.properties, [unique]: before.section }) });
  }

  /** Whether the rules differ from what the server has. */
  isDirty(): boolean {
    return !this.equals(this.#baseline);
  }

  /** Whether the draft holds the same rules, whatever the order of their members. */
  equals(rules: RuleSet): boolean {
    return canonical(this.#current) === canonical(rules);
  }

  /**
   * Takes over the rules the server stored. Pass the set that was sent: when the draft was changed since, that change
   * stays and the draft is still dirty.
   */
  markSaved(rules: RuleSet, sent?: RuleSet): void {
    if (!sent || this.equals(sent)) {
      this.load(rules);
      return;
    }

    this.#baseline = structuredClone(rules);
    this.#onChange();
  }

  /**
   * Takes in the rules the server has now, which may have been changed elsewhere. Without edits the draft becomes those
   * rules. Edits stay, and are compared with the new rules from then on; `conflict` means that saving them replaces
   * rules the editor has not seen.
   */
  refresh(rules: RuleSet): 'unchanged' | 'loaded' | 'conflict' {
    if (canonical(rules) === canonical(this.#baseline)) {
      return 'unchanged';
    }

    if (!this.isDirty() || this.equals(rules)) {
      this.load(rules);
      return 'loaded';
    }

    this.#baseline = structuredClone(rules);
    this.#onChange();
    return 'conflict';
  }

  /** Keeps up with aliases that change after the rules of a property were set. */
  noteAliases(properties: RulesProperty[]): void {
    for (const { unique, alias } of properties) {
      this.#aliases.set(unique, alias);
      if (this.#edited.has(unique)) {
        this.#edited.set(unique, alias);
      }
    }
  }

  /**
   * Fits the sections to the structure of the saved document type. The server matches properties by alias, so a
   * property that was removed and added again has its old key back after a save: a section without a property moves to
   * the property with its alias. When that one has rules too, the section edited last wins. Sections of properties,
   * tabs and groups that are gone are dropped. Property keys stored inside the rules follow their property the same way.
   * Rules that end with the property they point at are dropped when that is gone, but only for a property the draft has
   * seen: any other key can be of a composition.
   */
  rekey(properties: RulesProperty[], containerUniques: string[]): void {
    const present = new Set(properties.map((property) => property.unique));
    const uniqueByAlias = new Map(properties.map((property) => [property.alias, property.unique]));
    const moved = this.#movedKeys(present, uniqueByAlias);
    const gone = new Set([...this.#aliases.keys()].filter((unique) => !present.has(unique) && !moved.has(unique)));
    const editOrder = [...this.#edited.keys()];
    const rekeyed = new Map<string, { section: RuleSection; order: number }>();

    for (const [unique, section] of Object.entries(this.#current.properties)) {
      const alias = this.#edited.get(unique);
      const target = present.has(unique) ? unique : alias === undefined ? undefined : uniqueByAlias.get(alias);
      const order = editOrder.indexOf(unique);

      if (target !== undefined && order >= (rekeyed.get(target)?.order ?? -1)) {
        rekeyed.set(target, { section, order });
      }
    }

    // The server removed them too when it saved the document type, so that alone is nothing to save.
    this.#baseline = { ...this.#baseline, properties: this.#withoutReferences(this.#baseline.properties, gone) };
    this.#update({
      properties: this.#withoutReferences(
        Object.fromEntries([...rekeyed].map(([unique, { section }]) => [unique, this.#follow(section, moved)])),
        gone,
      ),
      containers: Object.fromEntries(
        Object.entries(this.#current.containers).filter(([unique]) => containerUniques.includes(unique)),
      ),
    });

    // The references to what is gone have moved by now. A property that takes the alias later is another property.
    for (const unique of this.#aliases.keys()) {
      if (!present.has(unique)) {
        this.#aliases.delete(unique);
      }
    }
  }

  /** Old key → new key, for the properties seen whose key is gone and whose alias is not. */
  #movedKeys(present: ReadonlySet<string>, uniqueByAlias: ReadonlyMap<string, string>): Map<string, string> {
    const moved = new Map<string, string>();

    for (const [unique, alias] of this.#aliases) {
      const target = uniqueByAlias.get(alias);

      if (!present.has(unique) && target !== undefined) {
        moved.set(unique, target);
      }
    }

    return moved;
  }

  #follow(section: RuleSection, moved: ReadonlyMap<string, string>): RuleSection {
    return this.#references.reduce(
      (result, reference) => (reference.read(result).some((key) => moved.has(key)) ? reference.rewrite(result, moved) : result),
      section,
    );
  }

  #withoutReferences(sections: Record<string, RuleSection>, gone: ReadonlySet<string>): Record<string, RuleSection> {
    const remove = (section: RuleSection) =>
      this.#references.reduce((result, reference) => reference.remove?.(result, gone) ?? result, section);

    return withoutEmpty(
      Object.fromEntries(Object.entries(sections).map(([unique, section]) => [unique, remove(section)])),
    );
  }

  #update(partial: Partial<RuleSet>): void {
    this.#current = { ...this.#current, ...partial };
    this.#onChange();
  }
}

function merge(section: RuleSection, partial: RuleSection): RuleSection {
  const merged = { ...section, ...structuredClone(partial) };

  return Object.fromEntries(Object.entries(merged).filter(([, value]) => value !== undefined));
}

function withSection(sections: Record<string, RuleSection>, unique: string, partial: RuleSection): Record<string, RuleSection> {
  return withoutEmpty({ ...sections, [unique]: merge(sections[unique] ?? {}, partial) });
}

function withoutEmpty(sections: Record<string, RuleSection>): Record<string, RuleSection> {
  return Object.fromEntries(Object.entries(sections).filter(([, section]) => Object.keys(section).length > 0));
}

/** JSON with sorted members and without empty sections, so that equal rules give equal text. */
function canonical(rules: RuleSet): string {
  const normalized = { ...rules, properties: withoutEmpty(rules.properties), containers: withoutEmpty(rules.containers) };

  return JSON.stringify(normalized, (_key, value: unknown) =>
    value !== null && typeof value === 'object' && !Array.isArray(value)
      ? Object.fromEntries(Object.entries(value).sort(([a], [b]) => (a < b ? -1 : 1)))
      : value,
  );
}
