// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Tests.Common.Builders;
using Umbraco.Cms.Tests.Common.Builders.Extensions;
using Umbraco.Community.DocTypeRules.Core.Protection;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Protection;

/// <summary>
/// Tests the registered <see cref="IProtectedContentQuery"/> against Umbraco's database. The tree is a page of type A
/// with a published child of type B, which has an unpublished child of type B.
/// </summary>
[TestFixture]
internal sealed class ProtectedContentQueryTests : DocTypeRulesTestBase
{
    private IContentType typeA = null!;
    private IContentType typeB = null!;
    private IContent parent = null!;
    private IContent child = null!;
    private IContent grandchild = null!;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    private IProtectedContentQuery Query => this.GetRequiredService<IProtectedContentQuery>();

    private IReadOnlySet<Guid> TypeB => new HashSet<Guid> { this.typeB.Key };

    /// <summary>
    /// Creates the types and the tree.
    /// </summary>
    /// <returns>A task.</returns>
    [SetUp]
    public async Task CreateTreeAsync()
    {
        this.typeA = await this.CreateTypeAsync("typeA");
        this.typeB = await this.CreateTypeAsync("typeB");
        this.parent = this.CreatePage("Parent", this.typeA, Constants.System.Root);
        this.child = this.CreatePage("Child", this.typeB, this.parent.Id);
        this.grandchild = this.CreatePage("Grandchild", this.typeB, this.child.Id);
        this.Publish(this.parent);
        this.Publish(this.child);
    }

    /// <summary>
    /// Pages of the given types at every depth below the page are counted.
    /// </summary>
    [Test]
    public void Counts_pages_of_the_types_below_a_page() =>
        Assert.That(this.Query.CountBelow(this.parent.Path, this.TypeB, publishedOnly: false), Is.EqualTo(2));

    /// <summary>
    /// The page that is looked below is not counted.
    /// </summary>
    [Test]
    public void Does_not_count_the_page_itself() =>
        Assert.That(this.Query.CountBelow(this.child.Path, this.TypeB, publishedOnly: false), Is.EqualTo(1));

    /// <summary>
    /// A path that only starts with the same characters is not below the page: the last digit is taken off the path of
    /// the child, so the child and grandchild start with it without being below it.
    /// </summary>
    [Test]
    public void Does_not_count_a_sibling_whose_path_only_starts_alike() =>
        Assert.That(this.Query.CountBelow(this.child.Path[..^1], this.TypeB, publishedOnly: false), Is.Zero);

    /// <summary>
    /// With published only, unpublished pages are left out.
    /// </summary>
    [Test]
    public void Published_only_counts_published_pages() =>
        Assert.That(this.Query.CountBelow(this.parent.Path, this.TypeB, publishedOnly: true), Is.EqualTo(1));

    /// <summary>
    /// Only the pages of the given types that are in the recycle bin are counted.
    /// </summary>
    [Test]
    public void Counts_pages_of_the_types_in_the_recycle_bin()
    {
        this.CreatePage("Kept", this.typeB, Constants.System.Root);
        Assert.That(this.Query.CountInRecycleBin(this.TypeB), Is.Zero);

        this.Trash(this.parent);

        Assert.That(this.Query.CountInRecycleBin(this.TypeB), Is.EqualTo(2));
    }

    /// <summary>
    /// The count of all pages of the types includes the recycle bin.
    /// </summary>
    [Test]
    public void Counts_all_pages_of_types_bin_included()
    {
        this.CreatePage("Kept", this.typeB, Constants.System.Root);
        this.Trash(this.child);

        Assert.That(this.Query.CountOfTypes(this.TypeB), Is.EqualTo(3));
    }

    /// <summary>
    /// The pages of the types are returned with what the decision needs, those in the recycle bin included.
    /// </summary>
    [Test]
    public void Pages_of_types_includes_trashed_pages()
    {
        IContent kept = this.CreatePage("Kept", this.typeB, Constants.System.Root);
        this.Trash(this.child);
        IContent trashed = this.ContentService.GetById(this.child.Id)!;
        IContent below = this.ContentService.GetById(this.grandchild.Id)!;

        Assert.That(
            this.Query.PagesOfTypes(new HashSet<Guid> { this.typeA.Key, this.typeB.Key }),
            Is.EquivalentTo(new[]
            {
                new PageInfo("Parent", this.typeA.Key, "typeA", this.parent.Path, true, false),
                new PageInfo("Kept", this.typeB.Key, "typeB", kept.Path, false, false),
                new PageInfo("Child", this.typeB.Key, "typeB", trashed.Path, true, true),
                new PageInfo("Grandchild", this.typeB.Key, "typeB", below.Path, false, true),
            }));
    }

    /// <summary>
    /// A document type that does not exist has no pages.
    /// </summary>
    [Test]
    public void Unknown_document_types_have_no_pages()
    {
        var unknown = new HashSet<Guid> { Guid.NewGuid() };

        Assert.Multiple(() =>
        {
            Assert.That(this.Query.CountOfTypes(unknown), Is.Zero);
            Assert.That(this.Query.PagesOfTypes(unknown), Is.Empty);
        });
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
