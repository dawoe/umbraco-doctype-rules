// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Http.Json;
using Umbraco.Cms.Api.Management.Controllers.Document;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Tests the creation restrictions through Umbraco's own document endpoints, as the backoffice calls them.
/// </summary>
[TestFixture]
internal sealed class CreationApiTests : RulesApiTestBase<MoveDocumentController>
{
    private const string DocumentUrl = "/umbraco/management/api/v1/document";

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    /// <summary>
    /// The only "once in CMS" page can be moved: it does not count itself.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Move_of_the_only_page_to_another_parent_succeeds()
    {
        (IContentType type, IContent parent, IContent otherParent) = await this.ArrangeAsync("dtrMoveOther", CreationMode.OnceInCms);
        IContent page = this.CreatePage("Only", type, parent.Id);

        using HttpResponseMessage response = await this.MoveAsync(page.Key, otherParent.Key);

        await AssertStatusAsync(response, HttpStatusCode.OK);
        Assert.That(this.ContentService.GetById(page.Key)!.ParentId, Is.EqualTo(otherParent.Id));
    }

    /// <summary>
    /// The only page can be moved to the root.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Move_of_the_only_page_to_the_root_succeeds()
    {
        (IContentType type, IContent parent, _) = await this.ArrangeAsync("dtrMoveRoot", CreationMode.OnceInCms);
        IContent page = this.CreatePage("Only", type, parent.Id);

        using HttpResponseMessage response = await this.MoveAsync(page.Key, null);

        await AssertStatusAsync(response, HttpStatusCode.OK);
        Assert.That(this.ContentService.GetById(page.Key)!.ParentId, Is.EqualTo(Constants.System.Root));
    }

    /// <summary>
    /// A move to the parent the page already has succeeds: Umbraco validates it before it finds that there is nothing to
    /// do.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Move_of_the_only_page_to_its_own_parent_succeeds()
    {
        (IContentType type, IContent parent, _) = await this.ArrangeAsync("dtrMoveOwn", CreationMode.OnceInCms);
        IContent page = this.CreatePage("Only", type, parent.Id);

        using HttpResponseMessage response = await this.MoveAsync(page.Key, parent.Key);

        await AssertStatusAsync(response, HttpStatusCode.OK);
        Assert.That(this.ContentService.GetById(page.Key)!.ParentId, Is.EqualTo(parent.Id));
    }

    /// <summary>
    /// A move beside another page of the type is refused: only the moving page is left out.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Move_beside_another_page_returns_400()
    {
        (IContentType type, IContent parent, IContent otherParent) = await this.ArrangeAsync("dtrMoveOver", CreationMode.OnceUnderParent);
        IContent page = this.CreatePage("Moving", type, parent.Id);
        this.CreatePage("Other", type, otherParent.Id);

        using HttpResponseMessage response = await this.MoveAsync(page.Key, otherParent.Key);

        await AssertStatusAsync(response, HttpStatusCode.BadRequest);
        Assert.That(this.ContentService.GetById(page.Key)!.ParentId, Is.EqualTo(parent.Id));
    }

    /// <summary>
    /// The first page is created and the second is refused.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_of_a_second_page_returns_400()
    {
        (IContentType type, IContent parent, IContent otherParent) = await this.ArrangeAsync("dtrCreate", CreationMode.OnceInCms);

        using HttpResponseMessage first = await this.CreateAsync("First", type.Key, parent.Key);
        using HttpResponseMessage second = await this.CreateAsync("Second", type.Key, otherParent.Key);

        await AssertStatusAsync(first, HttpStatusCode.Created);
        await AssertStatusAsync(second, HttpStatusCode.BadRequest);
    }

    private static async Task AssertStatusAsync(HttpResponseMessage response, HttpStatusCode expected) =>
        Assert.That(response.StatusCode, Is.EqualTo(expected), await response.Content.ReadAsStringAsync());

    // Signs in as an administrator and creates a restricted type with two pages it is allowed under.
    private async Task<(IContentType Type, IContent Parent, IContent OtherParent)> ArrangeAsync(string alias, CreationMode mode)
    {
        await this.AuthenticateAsNewUserAsync(alias, Constants.Security.AdminGroupKey);
        IContentType type = await this.CreateDocumentTypeAsync(alias);
        IContentType parentType = await this.CreateDocumentTypeAsync(alias + "Parent", type);
        var rules = new DocTypeRuleSet { Document = new() { Creation = new CreationRestriction { Mode = mode } } };
        SaveRulesResult saved = await this.GetRequiredService<IDocTypeRulesService>().SaveAsync(type.Key, rules, CancellationToken.None);
        Assert.That(saved.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', saved.Errors));
        return (
            type,
            this.CreatePage("Parent", parentType, Constants.System.Root),
            this.CreatePage("Other parent", parentType, Constants.System.Root));
    }

    private async Task<IContentType> CreateDocumentTypeAsync(string alias, params IContentType[] allowedChildren)
    {
        var type = new ContentType(this.GetRequiredService<IShortStringHelper>(), Constants.System.Root)
        {
            Alias = alias,
            Name = alias,
            Icon = "icon-document",
            AllowedAsRoot = true,
            AllowedContentTypes = allowedChildren.Select((child, index) => new ContentTypeSort(child.Key, index, child.Alias)).ToArray(),
        };
        var result = await this.GetRequiredService<IContentTypeService>().CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
        return type;
    }

    private IContent CreatePage(string name, IContentType type, int parentId)
    {
        var page = new Content(name, parentId, type);
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return page;
    }

    private Task<HttpResponseMessage> MoveAsync(Guid page, Guid? target) =>
        this.Client.PutAsJsonAsync(
            new Uri($"{DocumentUrl}/{page}/move", UriKind.Relative),
            new { target = target is { } id ? new { id } : null });

    private Task<HttpResponseMessage> CreateAsync(string name, Guid type, Guid parent) =>
        this.Client.PostAsJsonAsync(
            new Uri(DocumentUrl, UriKind.Relative),
            new
            {
                documentType = new { id = type },
                parent = new { id = parent },
                template = (object?)null,
                values = Array.Empty<object>(),
                variants = new[] { new { culture = (string?)null, segment = (string?)null, name } },
            });
}
