// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Protection;

/// <summary>
/// The texts of the refusals. English only.
/// </summary>
internal static class ProtectionMessages
{
    /// <summary>
    /// The notification category of every refusal.
    /// </summary>
    public const string Category = "Doctype Rules";

    /// <summary>
    /// A page with Prevent unpublish is unpublished.
    /// </summary>
    /// <param name="page">The name of the page.</param>
    /// <param name="type">The name of its document type.</param>
    /// <returns>The message.</returns>
    public static string CannotUnpublish(string page, string type) =>
        $"\"{page}\" cannot be unpublished: its document type \"{type}\" has the rule \"Prevent unpublish\". Switch the rule off on the document type first.";

    /// <summary>
    /// A page with Prevent delete is trashed or deleted.
    /// </summary>
    /// <param name="page">The name of the page.</param>
    /// <param name="type">The name of its document type.</param>
    /// <returns>The message.</returns>
    public static string CannotDelete(string page, string type) =>
        $"\"{page}\" cannot be deleted: its document type \"{type}\" has the rule \"Prevent delete\". Switch the rule off on the document type first.";

    /// <summary>
    /// A published page with Prevent unpublish is trashed or deleted.
    /// </summary>
    /// <param name="page">The name of the page.</param>
    /// <param name="type">The name of its document type.</param>
    /// <returns>The message.</returns>
    public static string CannotDeleteWhilePublished(string page, string type) =>
        $"\"{page}\" cannot be deleted while it is published: its document type \"{type}\" has the rule \"Prevent unpublish\". Switch the rule off on the document type first.";

    /// <summary>
    /// A page has protected pages below it.
    /// </summary>
    /// <param name="page">The name of the page.</param>
    /// <param name="verb">What was tried: "unpublished" or "deleted".</param>
    /// <param name="count">The number of protected pages below it.</param>
    /// <param name="rule">The name of the rule that protects them.</param>
    /// <returns>The message.</returns>
    public static string PagesBelow(string page, string verb, int count, string rule) =>
        $"\"{page}\" cannot be {verb}: {count} page(s) below it are protected by the rule \"{rule}\".";

    /// <summary>
    /// The recycle bin holds pages with Prevent delete.
    /// </summary>
    /// <param name="count">The number of those pages.</param>
    /// <returns>The message.</returns>
    public static string RecycleBin(int count) =>
        $"The recycle bin cannot be emptied: {count} page(s) in it are protected by the rule \"Prevent delete\". Restore them or switch the rule off on their document type.";

    /// <summary>
    /// A deleted document type, or one that inherits from it, has a rule and pages.
    /// </summary>
    /// <param name="type">The name of the document type that is deleted.</param>
    /// <param name="protectedType">The name of the document type that has the rule.</param>
    /// <param name="count">The number of pages of the protected type.</param>
    /// <returns>The message.</returns>
    public static string DocumentTypeOwnRule(string type, string protectedType, int count) =>
        $"The document type \"{type}\" cannot be deleted: \"{protectedType}\" has a protection rule and {count} page(s) of that type exist. Switch the rules off first.";

    /// <summary>
    /// A page of a deleted document type has protected pages below it.
    /// </summary>
    /// <param name="type">The name of the document type that is deleted.</param>
    /// <param name="rule">The name of the rule that protects the pages below.</param>
    /// <returns>The message.</returns>
    public static string DocumentTypePagesBelow(string type, string rule) =>
        $"The document type \"{type}\" cannot be deleted: its pages would be deleted, and page(s) below them are protected by the rule \"{rule}\".";
}
