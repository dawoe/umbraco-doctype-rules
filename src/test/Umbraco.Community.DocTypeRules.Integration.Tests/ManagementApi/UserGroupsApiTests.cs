// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Tests the endpoint that lists the user groups a rule can name.
/// </summary>
[TestFixture]
internal sealed class UserGroupsApiTests : RulesApiTestBase<GetUserGroupsController>
{
    private const string Path = "/user-groups";

    /// <summary>
    /// An anonymous caller gets 401.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Anonymous_Returns401()
    {
        using HttpResponseMessage response = await this.GetAsync(Path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    /// <summary>
    /// A user without the Settings section gets 403.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ContentUser_Returns403()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Content, "dtrGroupsContent");

        using HttpResponseMessage response = await this.GetAsync(Path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    /// <summary>
    /// A user who can edit document types gets every user group, ordered by name.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SettingsUser_GetsAllGroupsByName()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Settings, "dtrGroupsSettings");

        using HttpResponseMessage response = await this.GetAsync(Path);

        JsonArray items = (await ReadJsonAsync(response, HttpStatusCode.OK))["items"]!.AsArray();
        var groups = items.Select(item => (Alias: item!["alias"]!.GetValue<string>(), Name: item["name"]!.GetValue<string>())).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(groups, Does.Contain(("admin", "Administrators")));
            Assert.That(groups, Does.Contain(("dtrGroupsSettings", "dtrGroupsSettings")));
            Assert.That(groups.Select(group => group.Name), Is.Ordered.Using((IComparer<string>)StringComparer.OrdinalIgnoreCase));
        });
    }
}
