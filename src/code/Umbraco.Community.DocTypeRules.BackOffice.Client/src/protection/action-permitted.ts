/** What the editor can do with a page that a protection rule takes away. */
export type ProtectedAction = 'unpublish' | 'trash' | 'delete';

export type ProtectionState = { preventUnpublish: boolean; preventDelete: boolean; published: boolean };

/**
 * Whether the action is offered on a page, by the rules of its document type only. Pages below it are not looked at:
 * the server refuses for those.
 */
export const isActionPermitted = (action: ProtectedAction, state: ProtectionState): boolean => {
  switch (action) {
    case 'unpublish':
      return !state.preventUnpublish;
    case 'trash':
      // Trashing takes a published page offline.
      return !state.preventDelete && !(state.preventUnpublish && state.published);
    case 'delete':
      return !state.preventDelete;
  }
};

/** Whether any variant of a page is published, by the states of Umbraco's `DocumentVariantStateModel`. */
export const isPublished = (variants: Array<{ state?: string | null }>): boolean =>
  variants.some((variant) => variant.state === 'Published' || variant.state === 'PublishedPendingChanges');
