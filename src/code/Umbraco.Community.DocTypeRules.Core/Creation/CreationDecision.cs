// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Core.Creation;

/// <summary>
/// Decides whether a restricted document type may get a new page under a parent. A page that is copied, moved or
/// restored counts as a new page under its target.
/// </summary>
/// <param name="query">Counts the pages the decision is about.</param>
internal sealed class CreationDecision(ICreationCountQuery query)
{
    /// <summary>
    /// Decides whether a new page is allowed.
    /// </summary>
    /// <param name="restriction">The restriction of the document type.</param>
    /// <param name="documentTypeKey">The document type of the new page.</param>
    /// <param name="parentId">The id of the parent, -1 for the root.</param>
    /// <param name="exceptPageId">A page that does not count, with everything below it: the one being moved.</param>
    /// <returns><see cref="CreationRefusal.None"/> when allowed, otherwise the reason.</returns>
    public CreationRefusal Decide(
        CreationRestriction restriction,
        Guid documentTypeKey,
        int parentId,
        int? exceptPageId = null) =>
        restriction.Mode switch
        {
            CreationMode.OnceInCms when query.CountInTree(documentTypeKey, exceptPageId) > 0 =>
                CreationRefusal.OnceInCms,
            CreationMode.OnceUnderParent when query.CountChildren(parentId, documentTypeKey, exceptPageId) > 0 =>
                CreationRefusal.OnceUnderParent,
            CreationMode.OnceUnderAncestor when this.ExistsBelowBoundary(restriction, documentTypeKey, parentId, exceptPageId) =>
                CreationRefusal.OnceUnderAncestor,
            _ => CreationRefusal.None,
        };

    private bool ExistsBelowBoundary(
        CreationRestriction restriction,
        Guid documentTypeKey,
        int parentId,
        int? exceptPageId) =>
        restriction.BoundaryTypes is { Count: > 0 } boundaryTypes
        && query.NearestOfTypes(parentId, boundaryTypes) is { } boundaryId
        && query.CountBelow(boundaryId, documentTypeKey, exceptPageId) > 0;
}
