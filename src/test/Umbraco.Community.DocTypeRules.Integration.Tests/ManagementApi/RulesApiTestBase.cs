// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Api.Management.Controllers;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.ContentEditing;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Tests.Integration.ManagementApi;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Base of the Management API tests: the test server with real backoffice users and tokens. The test server runs the
/// package composers itself. The database is shared by the tests of a fixture, so each test uses its own names.
/// </summary>
/// <typeparam name="T">A controller of the fixture.</typeparam>
internal abstract class RulesApiTestBase<T> : ManagementApiTest<T>
    where T : ManagementApiControllerBase
{
    /// <summary>
    /// The base URL of the package's API.
    /// </summary>
    protected const string BaseUrl = "/umbraco/doctyperules/api/v1";

    private const string Password = "UmbracoAdmin123!";

    /// <inheritdoc />
    protected override Expression<Func<T, object>> MethodSelector { get; set; } = x => x.ToString()!;

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);
        DocTypeRulesTestSetup.UseSiteCaching(builder);

        // The test server does not discover the package's controllers by itself. The CustomMvcSetup hook of this test
        // package version (17.0.0) cannot be overridden, so the application part is added here.
        builder.Services.AddMvcCore().AddApplicationPart(typeof(GetRulesController).Assembly);
    }

    /// <summary>
    /// Signs the client in as a new user whose only group has access to one section.
    /// </summary>
    /// <param name="section">The section.</param>
    /// <param name="groupAlias">The alias of the new group; unique per fixture.</param>
    /// <returns>A task.</returns>
    protected async Task AuthenticateInNewGroupAsync(string section, string groupAlias)
    {
        var group = new UserGroup(this.GetRequiredService<IShortStringHelper>())
        {
            Name = groupAlias,
            Alias = groupAlias,
            Icon = "icon-users",
            HasAccessToAllLanguages = true,
        };
        group.AddAllowedSection(section);
        var created = await this.GetRequiredService<IUserGroupService>().CreateAsync(group, Constants.Security.SuperUserKey);
        Assert.That(created.Success, Is.True, $"Could not create the user group: {created.Status}");

        await this.AuthenticateAsNewUserAsync(groupAlias, created.Result.Key);
    }

    /// <summary>
    /// Signs the client in as a new user of an existing group.
    /// </summary>
    /// <param name="name">The name of the new user; unique per fixture.</param>
    /// <param name="groupKey">The key of the group.</param>
    /// <returns>A task.</returns>
    protected async Task AuthenticateAsNewUserAsync(string name, Guid groupKey)
    {
        string email = $"{name}@umbraco.com";
        await this.AuthenticateClientAsync(
            this.Client,
            async userService =>
            {
                var result = await userService.CreateAsync(
                    Constants.Security.SuperUserKey,
                    new UserCreateModel { Email = email, Name = name, UserName = email, UserGroupKeys = new HashSet<Guid> { groupKey } },
                    true);
                return (result.Result.CreatedUser!, Password);
            },
            $"{email}:{groupKey}");
    }

    /// <summary>
    /// Creates a document type with one group and one text property.
    /// </summary>
    /// <param name="alias">The alias; unique per fixture.</param>
    /// <param name="composition">A composition of the new type.</param>
    /// <returns>The document type.</returns>
    protected async Task<IContentType> CreateTypeAsync(string alias, IContentType? composition = null)
    {
        var shortStringHelper = this.GetRequiredService<IShortStringHelper>();
        var type = new ContentType(shortStringHelper, -1) { Alias = alias, Name = alias, Icon = "icon-document" };
        if (composition is not null)
        {
            Assert.That(type.AddContentType(composition), Is.True);
        }

        Assert.That(type.AddPropertyGroup(alias + "Group", alias + "Group"), Is.True);
        var propertyType = new PropertyType(shortStringHelper, Constants.PropertyEditors.Aliases.TextBox, ValueStorageType.Nvarchar)
        {
            Alias = alias + "Text",
            Name = alias + "Text",
            DataTypeId = Constants.DataTypes.Textbox,
        };
        Assert.That(type.AddPropertyType(propertyType, alias + "Group"), Is.True);

        var contentTypeService = this.GetRequiredService<IContentTypeService>();
        var result = await contentTypeService.CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
        return contentTypeService.Get(type.Key)!;
    }

    /// <summary>
    /// Gets a path below the base URL.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The response.</returns>
    protected Task<HttpResponseMessage> GetAsync(string path) =>
        this.Client.GetAsync(new Uri(BaseUrl + path, UriKind.Relative));

    /// <summary>
    /// Writes a body to the rules of a document type.
    /// </summary>
    /// <param name="key">The key of the document type.</param>
    /// <param name="body">The body.</param>
    /// <returns>The response.</returns>
    protected async Task<HttpResponseMessage> PutRulesAsync(Guid key, JsonNode body)
    {
        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        return await this.Client.PutAsync(new Uri($"{BaseUrl}/document-type/{key}", UriKind.Relative), content);
    }

    /// <summary>
    /// Asserts the status of a response and reads its JSON.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="expected">The expected status.</param>
    /// <returns>The JSON.</returns>
    protected static async Task<JsonNode> ReadJsonAsync(HttpResponseMessage response, System.Net.HttpStatusCode expected)
    {
        string body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(expected), body);
        return JsonNode.Parse(body)!;
    }
}
