// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;
using Umbraco.Community.DocTypeRules.Core;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Tests "show only when" through the Management API: saving it, reading it, the effective rules, warnings and the
/// OpenAPI document.
/// </summary>
[TestFixture]
internal sealed class ShowWhenApiTests : RulesApiTestBase<GetRulesController>
{
    /// <summary>
    /// A condition that is saved is read back as it was sent, without what only the effective rules have.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_ThenGet_ReturnsShowWhenAsSent()
    {
        await this.SignInAsync("dtrShowRoundTrip");
        IContentType type = await this.CreateToggleTypeAsync("dtrShowRoundTrip");
        var properties = new JsonObject { [Key(type, "First")] = ShowWhen(Key(type, "Toggle"), "equals", "true") };

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, Body(properties.DeepClone().AsObject()));
        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");

        JsonNode saved = await ReadJsonAsync(put, HttpStatusCode.OK);
        JsonNode read = await ReadJsonAsync(get, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(JsonNode.DeepEquals(saved["rules"]!["properties"], properties), Is.True, saved.ToJsonString());
            Assert.That(JsonNode.DeepEquals(read["rules"]!["properties"], properties), Is.True, read.ToJsonString());
            Assert.That(read.ToJsonString(), Does.Not.Contain("triggerAlias").And.Not.Contain("\"kind\""));
            Assert.That(read["warnings"]!.AsArray(), Is.Empty);
        });
    }

    /// <summary>
    /// A trigger of another document type is a 400, and nothing is stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_TriggerOfAnotherType_Returns400()
    {
        await this.SignInAsync("dtrShowForeign");
        IContentType type = await this.CreateToggleTypeAsync("dtrShowForeign");
        IContentType other = await this.CreateToggleTypeAsync("dtrShowOther");
        var properties = new JsonObject { [Key(type, "First")] = ShowWhen(Key(other, "Toggle"), "equals", "true") };

        await this.AssertRejectedAsync(
            type,
            properties,
            $"Show only when on '{type.Alias}First': the property it depends on does not exist on this document type or its compositions.");
    }

    /// <summary>
    /// Two conditions on one property are a 400, and nothing is stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_TwoConditions_Returns400()
    {
        await this.SignInAsync("dtrShowTwo");
        IContentType type = await this.CreateToggleTypeAsync("dtrShowTwo");
        JsonObject section = ShowWhen(Key(type, "Toggle"), "equals", "true");
        section["showWhen"]!.AsArray().Add(section["showWhen"]![0]!.DeepClone());

        await this.AssertRejectedAsync(
            type,
            new JsonObject { [Key(type, "First")] = section },
            $"Show only when on '{type.Alias}First': exactly one condition is supported.");
    }

    /// <summary>
    /// Properties that depend on each other are a 400 that names both, and nothing is stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_Cycle_Returns400NamingBothProperties()
    {
        await this.SignInAsync("dtrShowCycle");
        IContentType type = await this.CreateToggleTypeAsync("dtrShowCycle");
        var properties = new JsonObject
        {
            [Key(type, "First")] = ShowWhen(Key(type, "Second"), "isNotEmpty"),
            [Key(type, "Second")] = ShowWhen(Key(type, "First"), "isNotEmpty"),
        };

        const string Error = "Show only when: 'dtrShowCycleFirst' depends on 'dtrShowCycleSecond', which depends on "
            + "'dtrShowCycleFirst'. These properties would hide each other.";
        await this.AssertRejectedAsync(type, properties, Error);
    }

    /// <summary>
    /// A condition without a trigger or without one of the comparison names is a 400, and nothing is stored.
    /// </summary>
    /// <param name="index">The number of the case, for the names.</param>
    /// <param name="condition">The condition that is sent; <c>KEY</c> is the key of the trigger.</param>
    /// <returns>A task.</returns>
    [TestCase(1, """{"trigger":"KEY","comparison":"sometimes","value":"true"}""")]
    [TestCase(2, """{"trigger":"KEY","comparison":0,"value":"true"}""")]
    [TestCase(3, """{"trigger":"KEY","value":"true"}""")]
    [TestCase(4, """{"comparison":"equals","value":"true"}""")]
    public async Task Put_UnreadableCondition_Returns400(int index, string condition)
    {
        await this.SignInAsync($"dtrShowBad{index}");
        IContentType type = await this.CreateToggleTypeAsync($"dtrShowBad{index}");
        JsonNode sent = JsonNode.Parse(condition.Replace("KEY", Key(type, "Toggle"), StringComparison.Ordinal))!;
        var properties = new JsonObject { [Key(type, "First")] = new JsonObject { ["showWhen"] = new JsonArray(sent) } };

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, Body(properties));

        await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.That(await this.IsStoredAsync(type.Key), Is.False);
    }

    /// <summary>
    /// The effective rules of a type that uses a composition hold the composition's condition resolved: the alias and
    /// kind of the trigger instead of its key.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GetEffective_Composition_ReturnsTheResolvedCondition()
    {
        await this.SignInAsAdminAsync("dtrShowEffective");
        IContentType composition = await this.CreateToggleTypeAsync("dtrShowShared");
        IContentType type = await this.CreateTypeAsync("dtrShowUser", composition);
        await this.SaveAsync(composition, "First", ShowWhen(Key(composition, "Toggle"), "equals", "true"));

        using HttpResponseMessage response = await this.GetAsync($"/effective?key={type.Key}");

        JsonNode item = (await ReadJsonAsync(response, HttpStatusCode.OK))["items"]!.AsArray().Single()!;
        JsonNode condition = item["properties"]![Key(composition, "First")]!["showWhen"]!.AsArray().Single()!;
        Assert.Multiple(() =>
        {
            Assert.That(condition["triggerAlias"]!.GetValue<string>(), Is.EqualTo("dtrShowSharedToggle"));
            Assert.That(condition["kind"]!.GetValue<string>(), Is.EqualTo("boolean"));
            Assert.That(condition["comparison"]!.GetValue<string>(), Is.EqualTo("equals"));
            Assert.That(condition["value"]!.GetValue<string>(), Is.EqualTo("true"));
            Assert.That(condition.AsObject().ContainsKey("trigger"), Is.False);
        });
    }

    /// <summary>
    /// After the property is made mandatory, the effective rules show it and the rules of the type carry a warning.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MandatoryProperty_HasNoConditionAndAWarning()
    {
        await this.SignInAsAdminAsync("dtrShowMandatory");
        IContentType type = await this.CreateToggleTypeAsync("dtrShowMandatory");
        await this.SaveAsync(type, "First", ShowWhen(Key(type, "Toggle"), "equals", "true"));
        type.PropertyTypes.Single(p => p.Alias == "dtrShowMandatoryFirst").Mandatory = true;
        var update = await this.GetRequiredService<IContentTypeService>().UpdateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(update.Success, Is.True, update.Result.ToString());

        using HttpResponseMessage effective = await this.GetAsync($"/effective?key={type.Key}");
        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");

        JsonNode item = (await ReadJsonAsync(effective, HttpStatusCode.OK))["items"]!.AsArray().Single()!;
        JsonObject section = item["properties"]![Key(type, "First")]!.AsObject();
        JsonNode warning = (await ReadJsonAsync(get, HttpStatusCode.OK))["warnings"]!.AsArray().Single()!;
        Assert.Multiple(() =>
        {
            Assert.That(section.ContainsKey("showWhen"), Is.False);
            Assert.That(section["canHide"]!.GetValue<bool>(), Is.False);
            Assert.That(warning["code"]!.GetValue<string>(), Is.EqualTo("showWhen.mandatory"));
            Assert.That(warning["propertyKey"]!.GetValue<Guid>().ToString(), Is.EqualTo(Key(type, "First")));
        });
    }

    /// <summary>
    /// The OpenAPI document requires no condition on a property, and not what a condition leaves out.
    /// </summary>
    [Test]
    public void ShowWhen_is_optional_in_the_openapi_document()
    {
        OpenApiDocument document = this.GetRequiredService<ISwaggerProvider>().GetSwagger(DocTypeRulesConstants.ApiName);

        IOpenApiSchema stored = document.Components!.Schemas!["PropertyRulesModel"];
        IOpenApiSchema effective = document.Components.Schemas["EffectivePropertyRulesModel"];
        IOpenApiSchema condition = document.Components.Schemas["EffectiveConditionModel"];
        Assert.Multiple(() =>
        {
            Assert.That(stored.Properties!.Keys, Has.Member("showWhen"));
            Assert.That(stored.Required ?? new HashSet<string>(), Has.No.Member("showWhen"));
            Assert.That(effective.Properties!.Keys, Has.Member("showWhen"));
            Assert.That(effective.Required ?? new HashSet<string>(), Has.No.Member("showWhen"));
            Assert.That(condition.Properties!.Keys, Is.SupersetOf(new[] { "variesByCulture", "triggerVariesByCulture" }));
            Assert.That(
                condition.Required ?? new HashSet<string>(),
                Has.No.Member("variesByCulture").And.No.Member("triggerVariesByCulture"));
        });
    }

    /// <summary>
    /// The OpenAPI document lists the comparisons and the trigger kinds by name.
    /// </summary>
    [Test]
    public void The_openapi_document_names_the_comparisons_and_the_trigger_kinds()
    {
        OpenApiDocument document = this.GetRequiredService<ISwaggerProvider>().GetSwagger(DocTypeRulesConstants.ApiName);

        Assert.Multiple(() =>
        {
            Assert.That(
                Names(document.Components!.Schemas!["ConditionComparison"]),
                Is.EqualTo(new[] { "equals", "notEquals", "contains", "notContains", "isEmpty", "isNotEmpty" }));
            Assert.That(
                Names(document.Components.Schemas["TriggerKind"]),
                Is.EqualTo(new[] { "boolean", "text", "number", "list", "other" }));
        });
    }

    private static IEnumerable<string> Names(IOpenApiSchema schema) => schema.Enum!.Select(value => value.GetValue<string>());

    private static JsonObject ShowWhen(string trigger, string comparison, string? value = null)
    {
        var condition = new JsonObject { ["trigger"] = trigger, ["comparison"] = comparison };
        if (value is not null)
        {
            condition["value"] = value;
        }

        return new JsonObject { ["showWhen"] = new JsonArray(condition) };
    }

    private static JsonObject Body(JsonObject properties) => new()
    {
        ["rules"] = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["document"] = new JsonObject(),
            ["properties"] = properties,
            ["containers"] = new JsonObject(),
        },
    };

    // The key of the property whose alias is the alias of its type followed by the suffix.
    private static string Key(IContentType type, string suffix) =>
        type.PropertyTypes.Single(p => p.Alias == type.Alias + suffix).Key.ToString();

    private Task SignInAsync(string groupAlias) => this.AuthenticateInNewGroupAsync(Constants.Applications.Settings, groupAlias);

    // The rules of a type need the Settings section and the effective rules the Content section.
    private Task SignInAsAdminAsync(string name) => this.AuthenticateAsNewUserAsync(name, Constants.Security.AdminGroupKey);

    // A type with the text properties First and Second and a toggle.
    private async Task<IContentType> CreateToggleTypeAsync(string alias)
    {
        var shortStringHelper = this.GetRequiredService<IShortStringHelper>();
        var type = new ContentType(shortStringHelper, -1) { Alias = alias, Name = alias, Icon = "icon-document" };
        Assert.That(type.AddPropertyGroup(alias + "Group", alias + "Group"), Is.True);
        foreach ((string suffix, string editor, ValueStorageType storage, int dataType) in new[]
        {
            ("First", Constants.PropertyEditors.Aliases.TextBox, ValueStorageType.Nvarchar, Constants.DataTypes.Textbox),
            ("Second", Constants.PropertyEditors.Aliases.TextBox, ValueStorageType.Nvarchar, Constants.DataTypes.Textbox),
            ("Toggle", Constants.PropertyEditors.Aliases.Boolean, ValueStorageType.Integer, Constants.DataTypes.Boolean),
        })
        {
            var property = new PropertyType(shortStringHelper, editor, storage)
            {
                Alias = alias + suffix,
                Name = alias + suffix,
                DataTypeId = dataType,
            };
            Assert.That(type.AddPropertyType(property, alias + "Group"), Is.True);
        }

        var contentTypeService = this.GetRequiredService<IContentTypeService>();
        var result = await contentTypeService.CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
        return contentTypeService.Get(type.Key)!;
    }

    private async Task SaveAsync(IContentType type, string suffix, JsonObject section)
    {
        using HttpResponseMessage response =
            await this.PutRulesAsync(type.Key, Body(new JsonObject { [Key(type, suffix)] = section }));
        await ReadJsonAsync(response, HttpStatusCode.OK);
    }

    private async Task AssertRejectedAsync(IContentType type, JsonObject properties, string error)
    {
        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, Body(properties));

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.That(json["detail"]!.GetValue<string>(), Is.EqualTo(error));
        Assert.That(await this.IsStoredAsync(type.Key), Is.False);
    }

    private async Task<bool> IsStoredAsync(Guid key)
    {
        await using DocTypeRulesDbContext dbContext =
            await this.GetRequiredService<IDbContextFactory<DocTypeRulesDbContext>>().CreateDbContextAsync();
        return await dbContext.Records.AnyAsync(r => r.DocumentTypeKey == key);
    }
}
