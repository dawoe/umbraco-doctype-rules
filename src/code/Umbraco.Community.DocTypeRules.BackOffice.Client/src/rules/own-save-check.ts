/** Who sent an update event: this workspace, another one, or `unknown` when that cannot be told. */
export type UpdateSender = 'own' | 'foreign' | 'unknown';

/**
 * Tells this workspace's own save from a save of the same document type in another workspace. Umbraco puts the id of the
 * sending workspace in the event, but keeps that id in a protected field that any minor version may rename. Without the
 * field nothing can be recognised as an own save; that is reported once and never guessed.
 */
export class OwnSaveCheck {
  #report: (message: string) => void;
  #reported = false;

  constructor(report: (message: string) => void) {
    this.#report = report;
  }

  classify(workspace: object, eventUnique: string | undefined): UpdateSender {
    const { _workspaceEventUnique: own } = workspace as { _workspaceEventUnique?: unknown };

    if (typeof own !== 'string' || own === '') {
      this.#reportOnce();
      return 'unknown';
    }

    return eventUnique === own ? 'own' : 'foreign';
  }

  #reportOnce(): void {
    if (!this.#reported) {
      this.#reported = true;
      this.#report(
        'Umbraco.Community.DocTypeRules: the document type workspace of this Umbraco version has no "_workspaceEventUnique". ' +
          'The package cannot recognise the save of an existing document type, so changed rules are not saved with it.',
      );
    }
  }
}
