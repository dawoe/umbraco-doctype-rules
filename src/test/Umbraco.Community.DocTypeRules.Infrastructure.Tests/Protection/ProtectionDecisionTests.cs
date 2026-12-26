// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using Moq;
using Umbraco.Community.DocTypeRules.Core.Protection;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Protection;

/// <summary>
/// Tests for <see cref="ProtectionDecision"/>.
/// </summary>
internal sealed class ProtectionDecisionTests
{
    private const string Path = "-1,1100";

    private readonly Guid unpublishType = Guid.NewGuid();
    private readonly Guid deleteType = Guid.NewGuid();
    private readonly Guid freeType = Guid.NewGuid();

    private Mock<IProtectedContentQuery> query = null!;
    private ProtectionDecision decision = null!;
    private ProtectedTypes types = null!;

    /// <summary>
    /// Creates the decision over a strict query, with one type per rule.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.query = new Mock<IProtectedContentQuery>(MockBehavior.Strict);
        this.decision = new ProtectionDecision(this.query.Object);
        this.types = new ProtectedTypes(Set(this.unpublishType), Set(this.deleteType));
    }

    /// <summary>
    /// Without protected types every operation is allowed and nothing is counted.
    /// </summary>
    [Test]
    public void No_protected_types_asks_nothing()
    {
        PageInfo page = this.Page(this.unpublishType);

        Assert.Multiple(() =>
        {
            Assert.That(this.decision.Unpublish(page, ProtectedTypes.None), Is.Null);
            Assert.That(this.decision.Trash(page, ProtectedTypes.None), Is.Null);
            Assert.That(this.decision.Delete(page, ProtectedTypes.None), Is.Null);
            Assert.That(this.decision.EmptyRecycleBin(ProtectedTypes.None), Is.Null);
            Assert.That(
                this.decision.DeleteDocumentType("Home", [(this.unpublishType, "Home")], ProtectedTypes.None),
                Is.Null);
        });
        this.query.VerifyNoOtherCalls();
    }

    /// <summary>
    /// A page of a type with Prevent unpublish cannot be unpublished.
    /// </summary>
    [Test]
    public void Unpublish_of_a_page_with_prevent_unpublish_is_refused() =>
        Assert.That(
            this.decision.Unpublish(this.Page(this.unpublishType), this.types),
            Is.EqualTo(ProtectionMessages.CannotUnpublish("Page", "Type")));

    /// <summary>
    /// A published protected page below would go offline too.
    /// </summary>
    [Test]
    public void Unpublish_with_a_published_page_with_prevent_unpublish_below_is_refused()
    {
        this.Below(this.unpublishType, publishedOnly: true, count: 2);

        Assert.That(
            this.decision.Unpublish(this.Page(this.freeType), this.types),
            Is.EqualTo(ProtectionMessages.PagesBelow("Page", "unpublished", 2, "Prevent unpublish")));
    }

    /// <summary>
    /// A page without protection above or below can be unpublished.
    /// </summary>
    [Test]
    public void Unpublish_of_an_unprotected_page_without_protected_pages_below_is_allowed()
    {
        this.Below(this.unpublishType, publishedOnly: true, count: 0);

        Assert.That(this.decision.Unpublish(this.Page(this.freeType), this.types), Is.Null);
    }

    /// <summary>
    /// Prevent delete does not stop unpublishing.
    /// </summary>
    [Test]
    public void Unpublish_of_a_page_with_prevent_delete_is_allowed()
    {
        this.Below(this.unpublishType, publishedOnly: true, count: 0);

        Assert.That(this.decision.Unpublish(this.Page(this.deleteType), this.types), Is.Null);
    }

    /// <summary>
    /// A page of a type with Prevent delete cannot be trashed.
    /// </summary>
    [Test]
    public void Trash_of_a_page_with_prevent_delete_is_refused() =>
        Assert.That(
            this.decision.Trash(this.Page(this.deleteType), this.types),
            Is.EqualTo(ProtectionMessages.CannotDelete("Page", "Type")));

    /// <summary>
    /// Trashing takes a published page offline.
    /// </summary>
    [Test]
    public void Trash_of_a_published_page_with_prevent_unpublish_is_refused() =>
        Assert.That(
            this.decision.Trash(this.Page(this.unpublishType), this.types),
            Is.EqualTo(ProtectionMessages.CannotDeleteWhilePublished("Page", "Type")));

    /// <summary>
    /// A page that is offline already can be trashed.
    /// </summary>
    [Test]
    public void Trash_of_an_unpublished_page_with_prevent_unpublish_is_allowed()
    {
        this.NothingBelow();

        Assert.That(this.decision.Trash(this.Page(this.unpublishType, published: false), this.types), Is.Null);
    }

    /// <summary>
    /// A page with Prevent delete below blocks trashing, published or not.
    /// </summary>
    [Test]
    public void Trash_with_a_page_with_prevent_delete_below_is_refused()
    {
        this.Below(this.deleteType, publishedOnly: false, count: 3);

        Assert.That(
            this.decision.Trash(this.Page(this.freeType), this.types),
            Is.EqualTo(ProtectionMessages.PagesBelow("Page", "deleted", 3, "Prevent delete")));
    }

    /// <summary>
    /// A published page with Prevent unpublish below blocks trashing.
    /// </summary>
    [Test]
    public void Trash_with_a_published_page_with_prevent_unpublish_below_is_refused()
    {
        this.Below(this.deleteType, publishedOnly: false, count: 0);
        this.Below(this.unpublishType, publishedOnly: true, count: 1);

        Assert.That(
            this.decision.Trash(this.Page(this.freeType), this.types),
            Is.EqualTo(ProtectionMessages.PagesBelow("Page", "deleted", 1, "Prevent unpublish")));
    }

    /// <summary>
    /// A page without protection above or below can be trashed.
    /// </summary>
    [Test]
    public void Trash_of_an_unprotected_page_without_protected_pages_below_is_allowed()
    {
        this.NothingBelow();

        Assert.That(this.decision.Trash(this.Page(this.freeType), this.types), Is.Null);
    }

    /// <summary>
    /// A rule that no type has is not counted.
    /// </summary>
    [Test]
    public void A_rule_without_types_is_not_counted()
    {
        ProtectedTypes onlyDelete = new(FrozenSet<Guid>.Empty, Set(this.deleteType));
        ProtectedTypes onlyUnpublish = new(Set(this.unpublishType), FrozenSet<Guid>.Empty);
        this.Below(this.deleteType, publishedOnly: false, count: 0);
        this.Below(this.unpublishType, publishedOnly: true, count: 0);

        Assert.Multiple(() =>
        {
            Assert.That(this.decision.Unpublish(this.Page(this.freeType), onlyDelete), Is.Null);
            Assert.That(this.decision.EmptyRecycleBin(onlyUnpublish), Is.Null);
            Assert.That(this.decision.Trash(this.Page(this.freeType), onlyDelete), Is.Null);
            Assert.That(this.decision.Trash(this.Page(this.freeType), onlyUnpublish), Is.Null);
        });
        this.query.Verify(q => q.CountBelow(Path, It.IsAny<IReadOnlySet<Guid>>(), It.IsAny<bool>()), Times.Exactly(2));
        this.query.VerifyNoOtherCalls();
    }

    /// <summary>
    /// A page of a type with Prevent delete cannot be deleted, in the recycle bin or not.
    /// </summary>
    [Test]
    public void Delete_of_a_page_with_prevent_delete_is_refused() =>
        Assert.That(
            this.decision.Delete(this.Page(this.deleteType, trashed: true), this.types),
            Is.EqualTo(ProtectionMessages.CannotDelete("Page", "Type")));

    /// <summary>
    /// Deleting a published page directly takes it offline.
    /// </summary>
    [Test]
    public void Delete_of_a_published_page_with_prevent_unpublish_is_refused() =>
        Assert.That(
            this.decision.Delete(this.Page(this.unpublishType), this.types),
            Is.EqualTo(ProtectionMessages.CannotDeleteWhilePublished("Page", "Type")));

    /// <summary>
    /// A page with Prevent delete below a page in the recycle bin blocks deleting it.
    /// </summary>
    [Test]
    public void Delete_with_a_page_with_prevent_delete_below_is_refused()
    {
        this.Below(this.deleteType, publishedOnly: false, count: 1);

        Assert.That(
            this.decision.Delete(this.Page(this.freeType, trashed: true), this.types),
            Is.EqualTo(ProtectionMessages.PagesBelow("Page", "deleted", 1, "Prevent delete")));
    }

    /// <summary>
    /// A published page with Prevent unpublish below blocks deleting a page that is not in the recycle bin.
    /// </summary>
    [Test]
    public void Delete_with_a_published_page_with_prevent_unpublish_below_is_refused()
    {
        this.Below(this.deleteType, publishedOnly: false, count: 0);
        this.Below(this.unpublishType, publishedOnly: true, count: 4);

        Assert.That(
            this.decision.Delete(this.Page(this.freeType), this.types),
            Is.EqualTo(ProtectionMessages.PagesBelow("Page", "deleted", 4, "Prevent unpublish")));
    }

    /// <summary>
    /// A page in the recycle bin keeps its published state but is offline, as are the pages below it.
    /// </summary>
    [Test]
    public void Delete_of_a_trashed_published_page_ignores_prevent_unpublish()
    {
        this.Below(this.deleteType, publishedOnly: false, count: 0);

        Assert.That(this.decision.Delete(this.Page(this.unpublishType, trashed: true), this.types), Is.Null);
    }

    /// <summary>
    /// A page with Prevent delete in the recycle bin blocks emptying it.
    /// </summary>
    [Test]
    public void Empty_recycle_bin_with_a_page_with_prevent_delete_is_refused()
    {
        this.query.Setup(q => q.CountInRecycleBin(this.types.PreventDelete)).Returns(2);

        Assert.That(this.decision.EmptyRecycleBin(this.types), Is.EqualTo(ProtectionMessages.RecycleBin(2)));
    }

    /// <summary>
    /// A recycle bin without protected pages can be emptied.
    /// </summary>
    [Test]
    public void Empty_recycle_bin_without_protected_pages_is_allowed()
    {
        this.query.Setup(q => q.CountInRecycleBin(this.types.PreventDelete)).Returns(0);

        Assert.That(this.decision.EmptyRecycleBin(this.types), Is.Null);
    }

    /// <summary>
    /// The first deleted type that has a rule and pages is named.
    /// </summary>
    [Test]
    public void Document_type_with_a_rule_and_pages_is_refused()
    {
        this.OfType(this.unpublishType, 5);

        Assert.That(
            this.decision.DeleteDocumentType("Base", [(this.unpublishType, "Home")], this.types),
            Is.EqualTo(ProtectionMessages.DocumentTypeOwnRule("Base", "Home", 5)));
    }

    /// <summary>
    /// A rule on a type that inherits from the deleted type counts.
    /// </summary>
    [Test]
    public void Document_type_whose_inheriting_type_is_protected_is_refused()
    {
        this.OfType(this.deleteType, 1);

        Assert.That(
            this.decision.DeleteDocumentType(
                "Base",
                [(this.freeType, "Base"), (this.deleteType, "Settings")],
                this.types),
            Is.EqualTo(ProtectionMessages.DocumentTypeOwnRule("Base", "Settings", 1)));
    }

    /// <summary>
    /// A rule without pages protects nothing.
    /// </summary>
    [Test]
    public void Document_type_with_a_rule_but_without_pages_can_be_deleted()
    {
        this.OfType(this.unpublishType, 0);
        this.Pages([this.unpublishType]);

        Assert.That(
            this.decision.DeleteDocumentType("Home", [(this.unpublishType, "Home")], this.types),
            Is.Null);
    }

    /// <summary>
    /// The pages below the pages of a deleted type are lost, so a protected one blocks the deletion.
    /// </summary>
    [Test]
    public void Document_type_with_a_protected_page_below_one_of_its_pages_is_refused()
    {
        this.Pages([this.freeType], this.Page(this.freeType, path: "-1,1"), this.Page(this.freeType));
        this.Below(this.deleteType, publishedOnly: false, count: 0, path: "-1,1");
        this.Below(this.unpublishType, publishedOnly: true, count: 0, path: "-1,1");
        this.Below(this.deleteType, publishedOnly: false, count: 1);

        Assert.That(
            this.decision.DeleteDocumentType("Folder", [(this.freeType, "Folder")], this.types),
            Is.EqualTo(ProtectionMessages.DocumentTypePagesBelow("Folder", "Prevent delete")));
    }

    /// <summary>
    /// A published page with Prevent unpublish below a page of a deleted type blocks the deletion.
    /// </summary>
    [Test]
    public void Document_type_with_a_published_protected_page_below_one_of_its_pages_is_refused()
    {
        this.Pages([this.freeType], this.Page(this.freeType));
        this.Below(this.deleteType, publishedOnly: false, count: 0);
        this.Below(this.unpublishType, publishedOnly: true, count: 1);

        Assert.That(
            this.decision.DeleteDocumentType("Folder", [(this.freeType, "Folder")], this.types),
            Is.EqualTo(ProtectionMessages.DocumentTypePagesBelow("Folder", "Prevent unpublish")));
    }

    /// <summary>
    /// Umbraco deletes the pages in the recycle bin too, and refuses that when a page with Prevent delete is below one.
    /// </summary>
    [Test]
    public void Document_type_with_a_page_with_prevent_delete_below_a_trashed_page_is_refused()
    {
        this.Pages([this.freeType], this.Page(this.freeType, trashed: true));
        this.Below(this.deleteType, publishedOnly: false, count: 1);

        Assert.That(
            this.decision.DeleteDocumentType("Folder", [(this.freeType, "Folder")], this.types),
            Is.EqualTo(ProtectionMessages.DocumentTypePagesBelow("Folder", "Prevent delete")));
    }

    /// <summary>
    /// The pages below a page in the recycle bin are offline already.
    /// </summary>
    [Test]
    public void Document_type_ignores_prevent_unpublish_below_a_trashed_page()
    {
        this.Pages([this.freeType], this.Page(this.freeType, trashed: true));
        this.Below(this.deleteType, publishedOnly: false, count: 0);

        Assert.That(
            this.decision.DeleteDocumentType("Folder", [(this.freeType, "Folder")], this.types),
            Is.Null);
    }

    private static HashSet<Guid> Set(params Guid[] keys) => [.. keys];

    private PageInfo Page(Guid type, bool published = true, bool trashed = false, string path = Path) =>
        new("Page", type, "Type", path, published, trashed);

    private void Below(Guid type, bool publishedOnly, int count, string path = Path) =>
        this.query
            .Setup(q => q.CountBelow(path, It.Is<IReadOnlySet<Guid>>(s => s.SetEquals(Set(type))), publishedOnly))
            .Returns(count);

    private void NothingBelow()
    {
        this.Below(this.deleteType, publishedOnly: false, count: 0);
        this.Below(this.unpublishType, publishedOnly: true, count: 0);
    }

    private void OfType(Guid type, int count) =>
        this.query
            .Setup(q => q.CountOfTypes(It.Is<IReadOnlySet<Guid>>(s => s.SetEquals(Set(type)))))
            .Returns(count);

    private void Pages(Guid[] deleted, params PageInfo[] pages) =>
        this.query
            .Setup(q => q.PagesOfTypes(It.Is<IReadOnlySet<Guid>>(s => s.SetEquals(deleted))))
            .Returns(pages);
}
