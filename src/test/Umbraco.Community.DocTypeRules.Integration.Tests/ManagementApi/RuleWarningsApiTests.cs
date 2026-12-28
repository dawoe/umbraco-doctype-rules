// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Tests that the endpoints for the rules of a document type return the warnings of a registered provider.
/// </summary>
[TestFixture]
internal sealed class RuleWarningsApiTests : RulesApiTestBase<GetRulesController>
{
    /// <summary>
    /// Reading rules returns the warnings about them.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_ReturnsWarnings()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Settings, "dtrWarnGet");
        IContentType type = await this.CreateTypeAsync("dtrWarnGet");
        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, Body(type));
        await ReadJsonAsync(put, HttpStatusCode.OK);

        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");

        AssertWarnings(await ReadJsonAsync(get, HttpStatusCode.OK), type);
    }

    /// <summary>
    /// Writing rules returns the warnings about what was written.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_ReturnsWarnings()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Settings, "dtrWarnPut");
        IContentType type = await this.CreateTypeAsync("dtrWarnPut");

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, Body(type));

        AssertWarnings(await ReadJsonAsync(put, HttpStatusCode.OK), type);
    }

    /// <summary>
    /// A rule that names a user group that does not exist is saved, and warned about.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_UnknownUserGroup_ReturnsItsWarning()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Settings, "dtrWarnUnknownGroup");
        IContentType type = await this.CreateTypeAsync("dtrWarnUnknownGroup");
        Guid key = type.PropertyTypes.Single().Key;
        var body = new JsonObject
        {
            ["rules"] = new JsonObject
            {
                ["schemaVersion"] = 1,
                ["document"] = new JsonObject(),
                ["properties"] = new JsonObject { [key.ToString()] = new JsonObject { ["hideForGroups"] = new JsonArray("dtrNoSuchGroup") } },
                ["containers"] = new JsonObject(),
            },
        };

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, body);

        JsonNode response = await ReadJsonAsync(put, HttpStatusCode.OK);
        JsonNode warning = response["warnings"]!.AsArray().Single(w => w!["code"]!.GetValue<string>() == "unknownUserGroup")!;
        Assert.That(warning["propertyKey"]?.GetValue<Guid>(), Is.EqualTo(key), response.ToJsonString());
    }

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);
        builder.Services.AddSingleton<IRuleWarningProvider, EverySectionWarns>();
    }

    private static JsonObject Body(IContentType type) => new()
    {
        ["rules"] = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["document"] = new JsonObject(),
            ["properties"] = new JsonObject { [type.PropertyTypes.Single().Key.ToString()] = new JsonObject { ["marker"] = true } },
            ["containers"] = new JsonObject { [type.PropertyGroups.Single().Key.ToString()] = new JsonObject { ["marker"] = true } },
        },
    };

    private static void AssertWarnings(JsonNode response, IContentType type)
    {
        JsonArray warnings = response["warnings"]!.AsArray();

        Assert.That(warnings, Has.Count.EqualTo(2), response.ToJsonString());
        Assert.Multiple(() =>
        {
            Assert.That(warnings[0]!["code"]!.GetValue<string>(), Is.EqualTo("property"));
            Assert.That(warnings[0]!["message"]!.GetValue<string>(), Is.EqualTo($"A property of {type.Alias}."));
            Assert.That(warnings[0]!["propertyKey"]?.GetValue<Guid>(), Is.EqualTo(type.PropertyTypes.Single().Key));
            Assert.That(warnings[0]!["containerKey"], Is.Null);
            Assert.That(warnings[1]!["code"]!.GetValue<string>(), Is.EqualTo("container"));
            Assert.That(warnings[1]!["propertyKey"], Is.Null);
            Assert.That(warnings[1]!["containerKey"]?.GetValue<Guid>(), Is.EqualTo(type.PropertyGroups.Single().Key));
        });
    }

    private sealed class EverySectionWarns : IRuleWarningProvider
    {
        public IEnumerable<RuleWarning> GetWarnings(DocTypeRuleSet rules, IContentType contentType) =>
        [
            .. rules.Properties.Keys.Select(key => new RuleWarning("property", $"A property of {contentType.Alias}.", PropertyKey: key)),
            .. rules.Containers.Keys.Select(key => new RuleWarning("container", $"A container of {contentType.Alias}.", ContainerKey: key)),
        ];
    }
}
