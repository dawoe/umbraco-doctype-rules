// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Protection;

/// <summary>
/// Finds the pages the protection decision is about.
/// </summary>
internal interface IProtectedContentQuery
{
    /// <summary>
    /// Counts the pages of the given types whose path starts with "{path},".
    /// </summary>
    /// <param name="path">The path of the page to look below.</param>
    /// <param name="documentTypeKeys">The document types. Without types the count is 0 and nothing is queried.</param>
    /// <param name="publishedOnly">Whether to count published pages only.</param>
    /// <returns>The number of pages.</returns>
    int CountBelow(string path, IReadOnlySet<Guid> documentTypeKeys, bool publishedOnly);

    /// <summary>
    /// Counts the pages of the given types in the recycle bin.
    /// </summary>
    /// <param name="documentTypeKeys">The document types. Without types the count is 0 and nothing is queried.</param>
    /// <returns>The number of pages.</returns>
    int CountInRecycleBin(IReadOnlySet<Guid> documentTypeKeys);

    /// <summary>
    /// Counts all pages of the given types.
    /// </summary>
    /// <param name="documentTypeKeys">The document types. Without types the count is 0 and nothing is queried.</param>
    /// <returns>The number of pages.</returns>
    int CountOfTypes(IReadOnlySet<Guid> documentTypeKeys);

    /// <summary>
    /// Gets the pages of the given types, those in the recycle bin included, read in pages of 500.
    /// </summary>
    /// <param name="documentTypeKeys">The document types.</param>
    /// <returns>The pages.</returns>
    IEnumerable<PageInfo> PagesOfTypes(IReadOnlySet<Guid> documentTypeKeys);
}
