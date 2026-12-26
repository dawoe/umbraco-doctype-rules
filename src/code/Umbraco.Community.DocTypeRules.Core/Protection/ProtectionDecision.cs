// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Protection;

/// <summary>
/// Decides whether a page may be unpublished, trashed or deleted. Every method returns null when the operation is
/// allowed, otherwise the message of the refusal.
/// </summary>
/// <param name="query">Finds the pages the decision is about.</param>
internal sealed class ProtectionDecision(IProtectedContentQuery query)
{
    private const string PreventUnpublishRule = "Prevent unpublish";
    private const string PreventDeleteRule = "Prevent delete";

    /// <summary>
    /// Decides whether a page may be unpublished, entirely or one language.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="types">The protected document types.</param>
    /// <returns>Null when allowed, otherwise the message.</returns>
    public string? Unpublish(PageInfo page, ProtectedTypes types)
    {
        if (types.PreventUnpublish.Contains(page.DocumentTypeKey))
        {
            return ProtectionMessages.CannotUnpublish(page.Name, page.DocumentTypeName);
        }

        int count = this.PublishedBelow(page.Path, types);
        return count > 0
            ? ProtectionMessages.PagesBelow(page.Name, "unpublished", count, PreventUnpublishRule)
            : null;
    }

    /// <summary>
    /// Decides whether a page may be moved to the recycle bin.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="types">The protected document types.</param>
    /// <returns>Null when allowed, otherwise the message.</returns>
    public string? Trash(PageInfo page, ProtectedTypes types) => this.Remove(page, types, checkUnpublish: true);

    /// <summary>
    /// Decides whether a page may be deleted. A page in the recycle bin is offline already, so Prevent unpublish
    /// does not apply to it.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="types">The protected document types.</param>
    /// <returns>Null when allowed, otherwise the message.</returns>
    public string? Delete(PageInfo page, ProtectedTypes types) =>
        this.Remove(page, types, checkUnpublish: !page.Trashed);

    /// <summary>
    /// Decides whether the recycle bin may be emptied.
    /// </summary>
    /// <param name="types">The protected document types.</param>
    /// <returns>Null when allowed, otherwise the message.</returns>
    public string? EmptyRecycleBin(ProtectedTypes types)
    {
        if (types.PreventDelete.Count == 0)
        {
            return null;
        }

        int count = query.CountInRecycleBin(types.PreventDelete);
        return count > 0 ? ProtectionMessages.RecycleBin(count) : null;
    }

    /// <summary>
    /// Decides whether a document type may be deleted, which deletes its pages.
    /// </summary>
    /// <param name="typeName">The name of the document type that is deleted.</param>
    /// <param name="deleted">The key and name of that type and of every type that inherits from it.</param>
    /// <param name="types">The protected document types.</param>
    /// <returns>Null when allowed, otherwise the message.</returns>
    public string? DeleteDocumentType(string typeName, IReadOnlyList<(Guid Key, string Name)> deleted, ProtectedTypes types)
    {
        if (types.IsEmpty)
        {
            return null;
        }

        foreach ((Guid key, string name) in deleted)
        {
            if (!types.PreventUnpublish.Contains(key) && !types.PreventDelete.Contains(key))
            {
                continue;
            }

            int count = query.CountOfTypes(new HashSet<Guid> { key });
            if (count > 0)
            {
                return ProtectionMessages.DocumentTypeOwnRule(typeName, name, count);
            }
        }

        foreach (PageInfo page in query.PagesOfTypes(deleted.Select(type => type.Key).ToHashSet()))
        {
            // As in Delete. Pages in the recycle bin count too: Umbraco asks to delete them with the others, and
            // cannot finish deleting the type when that is refused.
            if (this.ProtectedBelow(page.Path, types, checkUnpublish: !page.Trashed) is { } below)
            {
                return ProtectionMessages.DocumentTypePagesBelow(typeName, below.Rule);
            }
        }

        return null;
    }

    private string? Remove(PageInfo page, ProtectedTypes types, bool checkUnpublish)
    {
        if (types.PreventDelete.Contains(page.DocumentTypeKey))
        {
            return ProtectionMessages.CannotDelete(page.Name, page.DocumentTypeName);
        }

        if (checkUnpublish && page.Published && types.PreventUnpublish.Contains(page.DocumentTypeKey))
        {
            return ProtectionMessages.CannotDeleteWhilePublished(page.Name, page.DocumentTypeName);
        }

        return this.ProtectedBelow(page.Path, types, checkUnpublish) is { } below
            ? ProtectionMessages.PagesBelow(page.Name, "deleted", below.Count, below.Rule)
            : null;
    }

    private (string Rule, int Count)? ProtectedBelow(string path, ProtectedTypes types, bool checkUnpublish)
    {
        if (types.PreventDelete.Count > 0)
        {
            int count = query.CountBelow(path, types.PreventDelete, publishedOnly: false);
            if (count > 0)
            {
                return (PreventDeleteRule, count);
            }
        }

        if (checkUnpublish)
        {
            int count = this.PublishedBelow(path, types);
            if (count > 0)
            {
                return (PreventUnpublishRule, count);
            }
        }

        return null;
    }

    private int PublishedBelow(string path, ProtectedTypes types) =>
        types.PreventUnpublish.Count > 0
            ? query.CountBelow(path, types.PreventUnpublish, publishedOnly: true)
            : 0;
}
