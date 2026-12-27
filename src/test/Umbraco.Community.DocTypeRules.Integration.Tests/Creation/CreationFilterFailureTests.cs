// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Entities;
using Umbraco.Cms.Core.Persistence.Repositories;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;
using Umbraco.Cms.Tests.Common.Builders;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Creation;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Creation;

/// <summary>
/// Tests that a read of the content type filter that fails once does not spoil the operation it runs in. The query is
/// the real one, on an entity repository that fails when a test asks for it.
/// </summary>
[TestFixture]
internal sealed class CreationFilterFailureTests : DocTypeRulesTestBase
{
    private Guid? failOnceFor;

    /// <summary>
    /// A move goes on after a failed read in the filter, and is really done: Umbraco would report success for a move
    /// that is rolled back because a scope in it did not complete.
    /// </summary>
    /// <param name="failing">What cannot be read: the parent, or the document type when its pages are counted.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_move_is_kept_after_a_failed_read([Values("parent", "type")] string failing)
    {
        ContentType contact = await this.CreateTypeAsync("contact");
        ContentType section = await this.CreateTypeAsync("section", contact);
        IContent source = this.CreatePage("Source", section, Constants.System.Root);
        IContent target = this.CreatePage("Target", section, Constants.System.Root);
        IContent page = this.CreatePage("Contact", contact, source.Id);
        var rules = new DocTypeRuleSet
        {
            Document = new() { Creation = new CreationRestriction { Mode = CreationMode.OnceUnderParent } },
        };
        SaveRulesResult saved = await this.GetRequiredService<IDocTypeRulesService>()
            .SaveAsync(contact.Key, rules, CancellationToken.None);
        Assert.That(saved.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', saved.Errors));
        this.failOnceFor = failing == "parent" ? target.Key : contact.Key;

        var result = await this.GetRequiredService<IContentEditingService>()
            .MoveAsync(page.Key, target.Key, Constants.Security.SuperUserKey);

        Assert.That(this.failOnceFor, Is.Null, "The read did not fail.");
        Assert.That(result.Status, Is.EqualTo(ContentEditingOperationStatus.Success));
        Assert.That(this.GetRequiredService<IContentService>().GetById(page.Id)!.ParentId, Is.EqualTo(target.Id));
    }

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);
        builder.Services.AddUnique<ICreationCountQuery>(_ => new CreationCountQuery(
            this.GetRequiredService<ICoreScopeProvider>(),
            this.GetRequiredService<IDocumentRepository>(),
            this.FailingOnce(this.GetRequiredService<IEntityRepository>())));
    }

    private IEntityRepository FailingOnce(IEntityRepository real)
    {
        var entities = new Mock<IEntityRepository>(MockBehavior.Strict);
        entities
            .Setup(e => e.Get(It.IsAny<Guid>(), It.IsAny<Guid>()))
            .Returns((Guid key, Guid objectType) =>
            {
                // The failure comes from inside the scope of the read, as a database error does.
                IEntitySlim? entity = real.Get(key, objectType);
                if (this.failOnceFor != key)
                {
                    return entity;
                }

                this.failOnceFor = null;
                throw new InvalidOperationException("Timed out.");
            });
        entities
            .Setup(e => e.GetAllPaths(It.IsAny<Guid>(), It.IsAny<int[]>()))
            .Returns((Guid objectType, int[] ids) => real.GetAllPaths(objectType, ids));
        return entities.Object;
    }

    private async Task<ContentType> CreateTypeAsync(string alias, params IContentType[] allowedChildren)
    {
        ContentType type = ContentTypeBuilder.CreateBasicContentType(alias, alias);
        type.AllowedAsRoot = true;
        type.AllowedContentTypes = allowedChildren.Select((child, index) => new ContentTypeSort(child.Key, index, child.Alias)).ToArray();
        var result = await this.GetRequiredService<IContentTypeService>().CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
        return type;
    }

    private IContent CreatePage(string name, IContentType type, int parentId)
    {
        var page = new Content(name, parentId, type);
        Assert.That(this.GetRequiredService<IContentService>().Save(page).Success, Is.True);
        return page;
    }
}
