// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Creation;

/// <summary>
/// Counts the pages a creation restriction is about. Pages in the recycle bin never count, and published state and
/// languages make no difference.
/// </summary>
/// <remarks>
/// Where a method takes a page to leave out, that page and everything below it is not counted; null leaves nothing
/// out.
/// </remarks>
internal interface ICreationCountQuery
{
    /// <summary>
    /// Finds the id of a page.
    /// </summary>
    /// <param name="pageKey">The key of the page.</param>
    /// <returns>The id; null when the page does not exist.</returns>
    int? FindPage(Guid pageKey);

    /// <summary>
    /// Counts the pages of a document type in the whole content tree.
    /// </summary>
    /// <param name="documentTypeKey">The document type.</param>
    /// <param name="exceptPageId">The page to leave out.</param>
    /// <returns>The number of pages.</returns>
    int CountInTree(Guid documentTypeKey, int? exceptPageId);

    /// <summary>
    /// Counts the pages of a document type among the children of a parent.
    /// </summary>
    /// <param name="parentId">The id of the parent, -1 for the root pages.</param>
    /// <param name="documentTypeKey">The document type.</param>
    /// <param name="exceptPageId">The page to leave out.</param>
    /// <returns>The number of pages.</returns>
    int CountChildren(int parentId, Guid documentTypeKey, int? exceptPageId);

    /// <summary>
    /// Counts the pages of a document type anywhere below a page.
    /// </summary>
    /// <param name="pageId">The id of the page.</param>
    /// <param name="documentTypeKey">The document type.</param>
    /// <param name="exceptPageId">The page to leave out.</param>
    /// <returns>The number of pages.</returns>
    int CountBelow(int pageId, Guid documentTypeKey, int? exceptPageId);

    /// <summary>
    /// Finds the page itself or its nearest ancestor of one of the document types.
    /// </summary>
    /// <param name="pageId">The id of the page to start at, -1 for the root.</param>
    /// <param name="documentTypeKeys">The document types looked for.</param>
    /// <returns>The id of the page found; null when there is none or <paramref name="pageId"/> is -1.</returns>
    int? NearestOfTypes(int pageId, IReadOnlyCollection<Guid> documentTypeKeys);
}
