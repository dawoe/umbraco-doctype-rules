// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Scoping;
using Umbraco.Cms.Tests.Common.Builders;
using Umbraco.Cms.Tests.Common.Builders.Extensions;
using Umbraco.Community.DocTypeRules.Core.Creation;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Creation;

/// <summary>
/// Tests the registered <see cref="ICreationCountQuery"/> against Umbraco's database, on this tree. Only the site and
/// its contact page are published.
/// <code>
/// site (site)
///   siteContact (contact)
///   section (section)
///     sectionContact (contact)
///     folder (folder)
///       deepContact (contact)
/// rootContact (contact)
/// </code>
/// </summary>
[TestFixture]
internal sealed class CreationCountQueryTests : DocTypeRulesTestBase
{
    private IContentType siteType = null!;
    private IContentType sectionType = null!;
    private IContentType folderType = null!;
    private IContentType contactType = null!;
    private IContent site = null!;
    private IContent siteContact = null!;
    private IContent section = null!;
    private IContent sectionContact = null!;
    private IContent folder = null!;
    private IContent deepContact = null!;
    private IContent rootContact = null!;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    private ICreationCountQuery Query => this.GetRequiredService<ICreationCountQuery>();

    private Guid Contact => this.contactType.Key;

    /// <summary>
    /// Creates the types and the tree.
    /// </summary>
    /// <returns>A task.</returns>
    [SetUp]
    public async Task CreateTreeAsync()
    {
        this.siteType = await this.CreateTypeAsync("site");
        this.sectionType = await this.CreateTypeAsync("section");
        this.folderType = await this.CreateTypeAsync("folder");
        this.contactType = await this.CreateTypeAsync("contact");
        this.site = this.CreatePage("Site", this.siteType, Constants.System.Root);
        this.siteContact = this.CreatePage("Site contact", this.contactType, this.site.Id);
        this.section = this.CreatePage("Section", this.sectionType, this.site.Id);
        this.sectionContact = this.CreatePage("Section contact", this.contactType, this.section.Id);
        this.folder = this.CreatePage("Folder", this.folderType, this.section.Id);
        this.deepContact = this.CreatePage("Deep contact", this.contactType, this.folder.Id);
        this.rootContact = this.CreatePage("Root contact", this.contactType, Constants.System.Root);
        this.Publish(this.site);
        this.Publish(this.siteContact);
    }

    /// <summary>
    /// A page is found by its key. The key of something else, and one that does not exist, finds nothing.
    /// </summary>
    [Test]
    public void Find_page_finds_pages_only() =>
        Assert.Multiple(() =>
        {
            Assert.That(this.Query.FindPage(this.deepContact.Key), Is.EqualTo(this.deepContact.Id));
            Assert.That(this.Query.FindPage(this.Contact), Is.Null);
            Assert.That(this.Query.FindPage(Guid.NewGuid()), Is.Null);
        });

    /// <summary>
    /// Every page of the type counts, at each depth, published or not, and pages of other types do not.
    /// </summary>
    [Test]
    public void Count_in_tree_counts_the_pages_of_the_type_at_every_depth() =>
        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountInTree(this.Contact, exceptPageId: null), Is.EqualTo(4));
            Assert.That(this.Query.CountInTree(this.siteType.Key, exceptPageId: null), Is.EqualTo(1));
        });

    /// <summary>
    /// A published page with a newer draft has two versions and is one page.
    /// </summary>
    [Test]
    public void A_published_page_with_changes_counts_once()
    {
        this.siteContact.Name = "Changed";
        Assert.That(this.ContentService.Save(this.siteContact).Success, Is.True);

        Assert.That(this.Query.CountChildren(this.site.Id, this.Contact, exceptPageId: null), Is.EqualTo(1));
    }

    /// <summary>
    /// Pages in the recycle bin do not count, those trashed with a page above them included.
    /// </summary>
    [Test]
    public void Count_in_tree_ignores_trashed_pages()
    {
        this.Trash(this.section);

        Assert.That(this.Query.CountInTree(this.Contact, exceptPageId: null), Is.EqualTo(2));
    }

    /// <summary>
    /// The page to leave out does not count, and neither does anything below it.
    /// </summary>
    [Test]
    public void Count_in_tree_leaves_out_a_page_and_everything_below_it() =>
        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountInTree(this.Contact, this.rootContact.Id), Is.EqualTo(3));
            Assert.That(this.Query.CountInTree(this.Contact, this.section.Id), Is.EqualTo(2));
            Assert.That(this.Query.CountInTree(this.sectionType.Key, this.section.Id), Is.Zero);
        });

    /// <summary>
    /// A page to leave out that does not exist leaves nothing out.
    /// </summary>
    [Test]
    public void A_page_to_leave_out_that_does_not_exist_changes_nothing() =>
        Assert.That(this.Query.CountInTree(this.Contact, int.MaxValue), Is.EqualTo(4));

    /// <summary>
    /// Only the direct children of the type count, under a page and at the root.
    /// </summary>
    [Test]
    public void Count_children_counts_direct_children_only() =>
        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountChildren(Constants.System.Root, this.Contact, exceptPageId: null), Is.EqualTo(1));
            Assert.That(this.Query.CountChildren(this.site.Id, this.Contact, exceptPageId: null), Is.EqualTo(1));
            Assert.That(this.Query.CountChildren(this.section.Id, this.Contact, exceptPageId: null), Is.EqualTo(1));
            Assert.That(this.Query.CountChildren(this.site.Id, this.folderType.Key, exceptPageId: null), Is.Zero);
        });

    /// <summary>
    /// A trashed child does not count under its old parent, nor at the root.
    /// </summary>
    [Test]
    public void Count_children_ignores_trashed_pages()
    {
        this.Trash(this.sectionContact);
        this.Trash(this.rootContact);

        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountChildren(this.section.Id, this.Contact, exceptPageId: null), Is.Zero);
            Assert.That(this.Query.CountChildren(Constants.System.Root, this.Contact, exceptPageId: null), Is.Zero);
        });
    }

    /// <summary>
    /// The children of a page in the recycle bin keep their parent, and do not count.
    /// </summary>
    [Test]
    public void Children_of_a_trashed_page_do_not_count()
    {
        this.Trash(this.section);

        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountChildren(this.section.Id, this.Contact, exceptPageId: null), Is.Zero);
            Assert.That(this.Query.CountBelow(this.section.Id, this.Contact, exceptPageId: null), Is.Zero);
        });
    }

    /// <summary>
    /// The page to leave out does not count among the children, nor do the children of a page that is left out.
    /// </summary>
    [Test]
    public void Count_children_leaves_out_a_page_and_everything_below_it()
    {
        this.CreatePage("Second", this.contactType, this.section.Id);

        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountChildren(this.section.Id, this.Contact, this.sectionContact.Id), Is.EqualTo(1));
            Assert.That(this.Query.CountChildren(this.section.Id, this.Contact, this.section.Id), Is.Zero);
            Assert.That(this.Query.CountChildren(Constants.System.Root, this.Contact, this.rootContact.Id), Is.Zero);
        });
    }

    /// <summary>
    /// The pages below a page count at every depth. The page itself does not, nor do pages elsewhere.
    /// </summary>
    [Test]
    public void Count_below_counts_every_depth_without_the_page_itself() =>
        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountBelow(this.site.Id, this.Contact, exceptPageId: null), Is.EqualTo(3));
            Assert.That(this.Query.CountBelow(this.section.Id, this.Contact, exceptPageId: null), Is.EqualTo(2));
            Assert.That(this.Query.CountBelow(this.section.Id, this.sectionType.Key, exceptPageId: null), Is.Zero);
        });

    /// <summary>
    /// A trashed page does not count below the page it was under.
    /// </summary>
    [Test]
    public void Count_below_ignores_trashed_pages()
    {
        this.Trash(this.folder);

        Assert.That(this.Query.CountBelow(this.section.Id, this.Contact, exceptPageId: null), Is.EqualTo(1));
    }

    /// <summary>
    /// The page to leave out does not count below a page, and neither does anything below it.
    /// </summary>
    [Test]
    public void Count_below_leaves_out_a_page_and_everything_below_it() =>
        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountBelow(this.site.Id, this.Contact, this.sectionContact.Id), Is.EqualTo(2));
            Assert.That(this.Query.CountBelow(this.site.Id, this.Contact, this.section.Id), Is.EqualTo(1));
        });

    /// <summary>
    /// A path that only starts with the same characters belongs to another page: it is neither below the page nor left
    /// out with it. The path of the root contact is set in the database to that of the site with a digit behind it.
    /// </summary>
    [Test]
    public void A_path_that_only_starts_alike_is_another_page()
    {
        using (IScope scope = this.GetRequiredService<IScopeProvider>().CreateScope())
        {
            int updated = scope.Database.Execute(
                "UPDATE umbracoNode SET path = @0 WHERE id = @1",
                this.site.Path + "1",
                this.rootContact.Id);
            Assert.That(updated, Is.EqualTo(1));
            scope.Complete();
        }

        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountBelow(this.site.Id, this.Contact, exceptPageId: null), Is.EqualTo(3));
            Assert.That(this.Query.CountInTree(this.Contact, this.site.Id), Is.EqualTo(1));
        });
    }

    /// <summary>
    /// A document type that does not exist has no pages.
    /// </summary>
    [Test]
    public void An_unknown_document_type_has_no_pages()
    {
        var unknown = Guid.NewGuid();

        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountInTree(unknown, exceptPageId: null), Is.Zero);
            Assert.That(this.Query.CountChildren(this.site.Id, unknown, exceptPageId: null), Is.Zero);
            Assert.That(this.Query.CountBelow(this.site.Id, unknown, exceptPageId: null), Is.Zero);
            Assert.That(this.Query.NearestOfTypes(this.folder.Id, [unknown]), Is.Null);
        });
    }

    /// <summary>
    /// A page that is itself of one of the types is the nearest.
    /// </summary>
    [Test]
    public void Nearest_of_types_is_the_page_itself_when_it_is_of_a_type() =>
        Assert.That(this.Query.NearestOfTypes(this.section.Id, [this.siteType.Key, this.sectionType.Key]), Is.EqualTo(this.section.Id));

    /// <summary>
    /// Otherwise the nearest ancestor is found, over pages of other types in between.
    /// </summary>
    [Test]
    public void Nearest_of_types_is_the_nearest_ancestor() =>
        Assert.That(this.Query.NearestOfTypes(this.folder.Id, [this.siteType.Key]), Is.EqualTo(this.site.Id));

    /// <summary>
    /// With one boundary inside another the inner one wins, whatever the order of the types.
    /// </summary>
    [Test]
    public void Nearest_of_types_is_the_inner_one_of_nested_boundaries() =>
        Assert.Multiple(() =>
        {
            Assert.That(this.Query.NearestOfTypes(this.folder.Id, [this.siteType.Key, this.sectionType.Key]), Is.EqualTo(this.section.Id));
            Assert.That(this.Query.NearestOfTypes(this.folder.Id, [this.sectionType.Key, this.siteType.Key]), Is.EqualTo(this.section.Id));
        });

    /// <summary>
    /// The inner one also wins when it is the older page, with the lower id: the tree decides, not the ids.
    /// </summary>
    [Test]
    public void Nearest_of_types_follows_the_tree_after_a_move()
    {
        IContent newSite = this.CreatePage("New site", this.siteType, Constants.System.Root);
        Assert.That(this.ContentService.Move(this.section, newSite.Id).Success, Is.True);

        Assert.That(this.Query.NearestOfTypes(this.folder.Id, [this.siteType.Key, this.sectionType.Key]), Is.EqualTo(this.section.Id));
        Assert.That(this.Query.NearestOfTypes(this.folder.Id, [this.siteType.Key]), Is.EqualTo(newSite.Id));
    }

    /// <summary>
    /// A page of one of the types in the recycle bin is not found, neither from itself nor from a page below it.
    /// </summary>
    [Test]
    public void Nearest_of_types_ignores_trashed_pages()
    {
        this.Trash(this.section);

        Assert.Multiple(() =>
        {
            Assert.That(this.Query.NearestOfTypes(this.section.Id, [this.sectionType.Key]), Is.Null);
            Assert.That(this.Query.NearestOfTypes(this.folder.Id, [this.sectionType.Key]), Is.Null);
        });
    }

    /// <summary>
    /// Nothing is found when no page above is of a type, at the root, for a page that does not exist and without types.
    /// </summary>
    [Test]
    public void Nearest_of_types_is_null_when_there_is_none() =>
        Assert.Multiple(() =>
        {
            Assert.That(this.Query.NearestOfTypes(this.siteContact.Id, [this.sectionType.Key]), Is.Null);
            Assert.That(this.Query.NearestOfTypes(Constants.System.Root, [this.siteType.Key]), Is.Null);
            Assert.That(this.Query.NearestOfTypes(int.MaxValue, [this.siteType.Key]), Is.Null);
            Assert.That(this.Query.NearestOfTypes(this.folder.Id, []), Is.Null);
        });

    /// <summary>
    /// Inside the scope of a running operation the query sees what that operation has written, as the copy of a branch
    /// needs.
    /// </summary>
    [Test]
    public void Reads_what_a_running_scope_has_written()
    {
        using IScope scope = this.GetRequiredService<IScopeProvider>().CreateScope();
        IContent copy = this.CreatePage("New section", this.sectionType, this.site.Id);
        this.CreatePage("New contact", this.contactType, copy.Id);

        Assert.Multiple(() =>
        {
            Assert.That(this.Query.NearestOfTypes(copy.Id, [this.sectionType.Key]), Is.EqualTo(copy.Id));
            Assert.That(this.Query.CountBelow(copy.Id, this.Contact, exceptPageId: null), Is.EqualTo(1));
        });
        scope.Complete();
    }

    private async Task<IContentType> CreateTypeAsync(string alias)
    {
        ContentType type = ContentTypeBuilder.CreateBasicContentType(alias, alias);
        var result = await this.GetRequiredService<IContentTypeService>().CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
        return type;
    }

    private IContent CreatePage(string name, IContentType type, int parentId)
    {
        Content page = new ContentBuilder().WithContentType(type).WithName(name).WithParentId(parentId).Build();
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return page;
    }

    private void Publish(IContent page) => Assert.That(this.ContentService.Publish(page, ["*"]).Success, Is.True);

    private void Trash(IContent page) => Assert.That(this.ContentService.MoveToRecycleBin(page).Success, Is.True);
}
