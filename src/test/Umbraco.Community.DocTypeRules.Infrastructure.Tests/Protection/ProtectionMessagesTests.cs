// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Protection;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Protection;

/// <summary>
/// Tests for <see cref="ProtectionMessages"/>: the texts of the spec's Messages table.
/// </summary>
internal sealed class ProtectionMessagesTests
{
    /// <summary>
    /// The category of every refusal is the name of the package.
    /// </summary>
    [Test]
    public void Category_is_the_package_name() =>
        Assert.That(ProtectionMessages.Category, Is.EqualTo("Doctype Rules"));

    /// <summary>
    /// Page itself, unpublish.
    /// </summary>
    [Test]
    public void Cannot_unpublish() =>
        Assert.That(
            ProtectionMessages.CannotUnpublish("Home", "Home page"),
            Is.EqualTo("\"Home\" cannot be unpublished: its document type \"Home page\" has the rule \"Prevent unpublish\". Switch the rule off on the document type first."));

    /// <summary>
    /// Page itself, trash or delete, rule Prevent delete.
    /// </summary>
    [Test]
    public void Cannot_delete() =>
        Assert.That(
            ProtectionMessages.CannotDelete("Home", "Home page"),
            Is.EqualTo("\"Home\" cannot be deleted: its document type \"Home page\" has the rule \"Prevent delete\". Switch the rule off on the document type first."));

    /// <summary>
    /// Page itself, trash or delete, published and Prevent unpublish.
    /// </summary>
    [Test]
    public void Cannot_delete_while_published() =>
        Assert.That(
            ProtectionMessages.CannotDeleteWhilePublished("Home", "Home page"),
            Is.EqualTo("\"Home\" cannot be deleted while it is published: its document type \"Home page\" has the rule \"Prevent unpublish\". Switch the rule off on the document type first."));

    /// <summary>
    /// Pages below.
    /// </summary>
    [Test]
    public void Pages_below() =>
        Assert.That(
            ProtectionMessages.PagesBelow("Home", "unpublished", 1, "Prevent unpublish"),
            Is.EqualTo("\"Home\" cannot be unpublished: 1 page(s) below it are protected by the rule \"Prevent unpublish\"."));

    /// <summary>
    /// Empty recycle bin.
    /// </summary>
    [Test]
    public void Recycle_bin() =>
        Assert.That(
            ProtectionMessages.RecycleBin(2),
            Is.EqualTo("The recycle bin cannot be emptied: 2 page(s) in it are protected by the rule \"Prevent delete\". Restore them or switch the rule off on their document type."));

    /// <summary>
    /// Document type, own rule.
    /// </summary>
    [Test]
    public void Document_type_own_rule() =>
        Assert.That(
            ProtectionMessages.DocumentTypeOwnRule("Base", "Home page", 3),
            Is.EqualTo("The document type \"Base\" cannot be deleted: \"Home page\" has a protection rule and 3 page(s) of that type exist. Switch the rules off first."));

    /// <summary>
    /// Document type, pages below.
    /// </summary>
    [Test]
    public void Document_type_pages_below() =>
        Assert.That(
            ProtectionMessages.DocumentTypePagesBelow("Folder", "Prevent delete"),
            Is.EqualTo("The document type \"Folder\" cannot be deleted: its pages would be deleted, and page(s) below them are protected by the rule \"Prevent delete\"."));
}
