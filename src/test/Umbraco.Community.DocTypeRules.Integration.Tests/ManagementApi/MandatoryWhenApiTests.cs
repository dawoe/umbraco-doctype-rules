// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;
using Umbraco.Community.DocTypeRules.Core;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Tests "mandatory when" through the Management API: saving it, reading it, the effective rules, warnings, the OpenAPI
/// document and Umbraco's own publish endpoint.
/// </summary>
[TestFixture]
internal sealed class MandatoryWhenApiTests : RulesApiTestBase<GetRulesController>
{
    /// <summary>
    /// A condition that is saved is read back as it was sent, without what only the effective rules have.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_ThenGet_ReturnsMandatoryWhenAsSent()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Settings, "dtrMandatoryRoundTrip");
        IContentType type = await this.CreateButtonTypeAsync("dtrMandatoryRoundTrip");
        var properties = new JsonObject { [Key(type, "Text")] = MandatoryWhen(type) };

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, Body(properties.DeepClone().AsObject()));
        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");

        JsonNode saved = await ReadJsonAsync(put, HttpStatusCode.OK);
        JsonNode read = await ReadJsonAsync(get, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(JsonNode.DeepEquals(saved["rules"]!["properties"], properties), Is.True, saved.ToJsonString());
            Assert.That(JsonNode.DeepEquals(read["rules"]!["properties"], properties), Is.True, read.ToJsonString());
            Assert.That(read.ToJsonString(), Does.Not.Contain("triggerAlias"));
            Assert.That(read["warnings"]!.AsArray(), Is.Empty);
        });
    }

    /// <summary>
    /// The effective rules hold the condition with the alias and kind of the trigger instead of its key.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GetEffective_ReturnsTheResolvedCondition()
    {
        await this.SignInAsAdminAsync("dtrMandatoryEffective");
        IContentType type = await this.CreateButtonTypeAsync("dtrMandatoryEffective");
        await this.SaveAsync(type, MandatoryWhen(type));

        JsonNode condition = (await this.GetEffectiveAsync(type))["mandatoryWhen"]!.AsArray().Single()!;

        Assert.Multiple(() =>
        {
            Assert.That(condition["triggerAlias"]!.GetValue<string>(), Is.EqualTo("dtrMandatoryEffectiveToggle"));
            Assert.That(condition["kind"]!.GetValue<string>(), Is.EqualTo("boolean"));
            Assert.That(condition["comparison"]!.GetValue<string>(), Is.EqualTo("equals"));
            Assert.That(condition["value"]!.GetValue<string>(), Is.EqualTo("true"));
            Assert.That(condition.AsObject().ContainsKey("trigger"), Is.False);
        });
    }

    /// <summary>
    /// After Umbraco makes the property mandatory the rule is left out, with a warning.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MandatoryProperty_HasNoConditionAndAWarning()
    {
        await this.SignInAsAdminAsync("dtrMandatoryAlways");
        IContentType type = await this.CreateButtonTypeAsync("dtrMandatoryAlways");
        await this.SaveAsync(type, MandatoryWhen(type));
        type.PropertyTypes.Single(p => p.Alias == "dtrMandatoryAlwaysText").Mandatory = true;
        var update = await this.GetRequiredService<IContentTypeService>().UpdateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(update.Success, Is.True, update.Result.ToString());

        JsonObject effective = await this.GetEffectiveAsync(type);

        Assert.That(effective.ContainsKey("mandatoryWhen"), Is.False, effective.ToJsonString());
        await this.AssertWarningAsync(type, "mandatoryWhen.mandatory");
    }

    /// <summary>
    /// A property that is hidden for the group of the user stays visible when it can become mandatory, with a warning.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task HiddenProperty_StaysVisibleWithAWarning()
    {
        await this.SignInAsAdminAsync("dtrMandatoryHidden");
        IContentType type = await this.CreateButtonTypeAsync("dtrMandatoryHidden");
        var hidden = new JsonObject { ["hideForGroups"] = new JsonArray(Constants.Security.AdminGroupAlias) };
        await this.SaveAsync(type, hidden.DeepClone().AsObject());
        Assert.That((await this.GetEffectiveAsync(type))["hidden"]!.GetValue<bool>(), Is.True, "Without the condition the property is hidden.");

        JsonObject both = MandatoryWhen(type);
        both["hideForGroups"] = hidden["hideForGroups"]!.DeepClone();
        await this.SaveAsync(type, both);

        JsonObject effective = await this.GetEffectiveAsync(type);
        Assert.Multiple(() =>
        {
            Assert.That(effective.ContainsKey("mandatoryWhen"), Is.True);
            Assert.That(effective.ContainsKey("hidden"), Is.False);
            Assert.That(effective.ContainsKey("canHide"), Is.False);
        });
        await this.AssertWarningAsync(type, "hideIgnoredMandatoryWhen");
    }

    /// <summary>
    /// The backoffice's publish request is a 400 that names the property.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Publish_EmptyText_Returns400NamingTheProperty()
    {
        await this.SignInAsAdminAsync("dtrMandatoryPublish");
        IContentType type = await this.CreateButtonTypeAsync("dtrMandatoryPublish");
        await this.SaveAsync(type, MandatoryWhen(type));
        IContentService contentService = this.GetRequiredService<IContentService>();
        var page = new Content("Home", Constants.System.Root, type);
        page.SetValue("dtrMandatoryPublishToggle", 1);
        Assert.That(contentService.Save(page).Success, Is.True);

        using var body = new StringContent("""{"publishSchedules":[{"culture":null}]}""", Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await this.Client.PutAsync(
            new Uri($"/umbraco/management/api/v1/document/{page.Key}/publish", UriKind.Relative),
            body);

        JsonNode problem = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.Multiple(() =>
        {
            Assert.That(problem["title"]!.GetValue<string>(), Is.EqualTo("Invalid document"));
            Assert.That(
                problem["invalidProperties"]!.AsArray().Select(alias => alias!.GetValue<string>()),
                Is.EqualTo(new[] { "dtrMandatoryPublishText" }));
            Assert.That(contentService.GetById(page.Id)!.Published, Is.False);
        });
    }

    /// <summary>
    /// The OpenAPI document does not require the condition.
    /// </summary>
    /// <param name="model">The model.</param>
    [TestCase("PropertyRulesModel")]
    [TestCase("EffectivePropertyRulesModel")]
    public void MandatoryWhen_is_optional_in_the_openapi_document(string model)
    {
        IOpenApiSchema schema = this.GetRequiredService<ISwaggerProvider>()
            .GetSwagger(DocTypeRulesConstants.ApiName).Components!.Schemas![model];

        Assert.That(schema.Properties!.Keys, Has.Member("mandatoryWhen"));
        Assert.That(schema.Required ?? new HashSet<string>(), Has.No.Member("mandatoryWhen"));
    }

    private static JsonObject MandatoryWhen(IContentType type) => new()
    {
        ["mandatoryWhen"] = new JsonArray(
            new JsonObject { ["trigger"] = Key(type, "Toggle"), ["comparison"] = "equals", ["value"] = "true" }),
    };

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

    // The rules of a type need the Settings section and the effective rules the Content section.
    private Task SignInAsAdminAsync(string name) => this.AuthenticateAsNewUserAsync(name, Constants.Security.AdminGroupKey);

    // The type of the base, with a toggle.
    private async Task<IContentType> CreateButtonTypeAsync(string alias)
    {
        IContentType type = await this.CreateTypeAsync(alias);
        type.AllowedAsRoot = true;
        var toggle = new PropertyType(
            this.GetRequiredService<IShortStringHelper>(),
            Constants.PropertyEditors.Aliases.Boolean,
            ValueStorageType.Integer)
        {
            Alias = alias + "Toggle",
            Name = alias + "Toggle",
            DataTypeId = Constants.DataTypes.Boolean,
        };
        Assert.That(type.AddPropertyType(toggle, alias + "Group"), Is.True);
        var contentTypeService = this.GetRequiredService<IContentTypeService>();
        var update = await contentTypeService.UpdateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(update.Success, Is.True, update.Result.ToString());
        return contentTypeService.Get(type.Key)!;
    }

    // Saves the rules of the text.
    private async Task SaveAsync(IContentType type, JsonObject section)
    {
        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, Body(new JsonObject { [Key(type, "Text")] = section }));
        await ReadJsonAsync(response, HttpStatusCode.OK);
    }

    // The effective rules of the text.
    private async Task<JsonObject> GetEffectiveAsync(IContentType type)
    {
        using HttpResponseMessage response = await this.GetAsync($"/effective?key={type.Key}");
        JsonNode item = (await ReadJsonAsync(response, HttpStatusCode.OK))["items"]!.AsArray().Single()!;
        return item["properties"]![Key(type, "Text")]!.AsObject();
    }

    private async Task AssertWarningAsync(IContentType type, string code)
    {
        using HttpResponseMessage response = await this.GetAsync($"/document-type/{type.Key}");
        JsonNode warning = (await ReadJsonAsync(response, HttpStatusCode.OK))["warnings"]!.AsArray().Single()!;
        Assert.That(warning["code"]!.GetValue<string>(), Is.EqualTo(code));
        Assert.That(warning["propertyKey"]!.GetValue<Guid>().ToString(), Is.EqualTo(Key(type, "Text")));
    }
}
