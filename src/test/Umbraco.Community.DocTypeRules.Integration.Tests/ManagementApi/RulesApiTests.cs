// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;
using Umbraco.Community.DocTypeRules.BackOffice.Models;
using Umbraco.Community.DocTypeRules.Core;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Tests the endpoints that read and write the rules of a document type.
/// </summary>
[TestFixture]
internal sealed class RulesApiTests : RulesApiTestBase<GetRulesController>
{
    /// <summary>
    /// An anonymous caller gets 401.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Anonymous_Returns401()
    {
        var key = Guid.NewGuid();

        using HttpResponseMessage get = await this.GetAsync($"/document-type/{key}");
        using HttpResponseMessage put = await this.PutRulesAsync(key, Body());

        Assert.Multiple(() =>
        {
            Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        });
    }

    /// <summary>
    /// A user without the Settings section gets 403.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ContentUser_Returns403()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Content, "dtrRulesContent");
        var key = Guid.NewGuid();

        using HttpResponseMessage get = await this.GetAsync($"/document-type/{key}");
        using HttpResponseMessage put = await this.PutRulesAsync(key, Body());

        Assert.Multiple(() =>
        {
            Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        });
    }

    /// <summary>
    /// Reading the rules of an unknown document type is a 404.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_UnknownKey_Returns404()
    {
        await this.SignInAsync("dtrGet404");

        using HttpResponseMessage response = await this.GetAsync($"/document-type/{Guid.NewGuid()}");

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.NotFound);
        Assert.That(json["detail"]!.GetValue<string>(), Is.Not.Empty);
    }

    /// <summary>
    /// A document type without rules has an empty set.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_TypeWithoutRules_ReturnsEmptySet()
    {
        await this.SignInAsync("dtrGetEmpty");
        IContentType type = await this.CreateTypeAsync("dtrEmpty");

        using HttpResponseMessage response = await this.GetAsync($"/document-type/{type.Key}");

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(json["rules"]!["schemaVersion"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(json["rules"]!["document"]!.AsObject(), Is.Empty);
            Assert.That(json["rules"]!["properties"]!.AsObject(), Is.Empty);
            Assert.That(json["rules"]!["containers"]!.AsObject(), Is.Empty);
            Assert.That(json["warnings"]!.AsArray(), Is.Empty);
        });
    }

    /// <summary>
    /// Writing rules of an unknown document type is a 404 and stores nothing.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_UnknownKey_Returns404AndStoresNothing()
    {
        await this.SignInAsync("dtrPut404");
        var key = Guid.NewGuid();

        using HttpResponseMessage response = await this.PutRulesAsync(key, Body());

        await ReadJsonAsync(response, HttpStatusCode.NotFound);
        Assert.That(await this.IsStoredAsync(key), Is.False);
    }

    /// <summary>
    /// Rules of a property of another type are a 400 that names the key, and nothing is stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_ForeignPropertyKey_Returns400NamingTheKey()
    {
        await this.SignInAsync("dtrPut400");
        IContentType type = await this.CreateTypeAsync("dtrInvalid");
        var foreign = Guid.NewGuid();
        JsonNode body = Body();
        body["rules"]!["properties"]![foreign.ToString()] = new JsonObject { ["x"] = true };

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, body);

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.That(json["detail"]!.GetValue<string>(), Does.Contain(foreign.ToString()));
        Assert.That(await this.IsStoredAsync(type.Key), Is.False);
    }

    /// <summary>
    /// A body without rules is a 400.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_WithoutRules_Returns400()
    {
        await this.SignInAsync("dtrNoRules");
        IContentType type = await this.CreateTypeAsync("dtrNoRules");

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, new JsonObject());

        await ReadJsonAsync(response, HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// What is written is read back, including members this version does not know.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_ThenGet_ReturnsWhatWasSent_IncludingUnknownMembers()
    {
        await this.SignInAsync("dtrRoundTrip");
        IContentType type = await this.CreateTypeAsync("dtrRoundTrip");
        string property = type.PropertyTypes.Single().Key.ToString();
        string container = type.PropertyGroups.Single().Key.ToString();
        var rules = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["document"] = new JsonObject { ["FutureRule"] = new JsonObject { ["Mixed_Case"] = 1, ["empty"] = null } },
            ["properties"] = new JsonObject { [property] = new JsonObject { ["futureProperty"] = new JsonArray("a", "b") } },
            ["containers"] = new JsonObject { [container] = new JsonObject { ["futureContainer"] = true } },
            ["futureSection"] = new JsonObject { ["enabled"] = true },
        };

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, new JsonObject { ["rules"] = rules.DeepClone() });
        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");

        JsonNode saved = await ReadJsonAsync(put, HttpStatusCode.OK);
        JsonNode read = await ReadJsonAsync(get, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(JsonNode.DeepEquals(saved["rules"], rules), Is.True, saved.ToJsonString());
            Assert.That(JsonNode.DeepEquals(read["rules"], rules), Is.True, read.ToJsonString());
        });
    }

    /// <summary>
    /// The user group lists of properties and containers are saved and returned.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task User_group_lists_are_saved_and_returned()
    {
        await this.SignInAsync("dtrGroupLists");
        IContentType type = await this.CreateTypeAsync("dtrGroupLists");
        string property = type.PropertyTypes.Single().Key.ToString();
        string container = type.PropertyGroups.Single().Key.ToString();
        JsonNode body = Body();
        body["rules"]!["properties"]![property] = new JsonObject
        {
            ["hideForGroups"] = new JsonArray("editor"),
            ["readOnlyForGroups"] = new JsonArray("writer"),
        };
        body["rules"]!["containers"]![container] = new JsonObject { ["hideForGroups"] = new JsonArray("translator") };

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, body);
        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");

        JsonNode saved = await ReadJsonAsync(put, HttpStatusCode.OK);
        JsonNode read = await ReadJsonAsync(get, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            foreach (JsonNode json in new[] { saved, read })
            {
                Assert.That(JsonNode.DeepEquals(json["rules"], body["rules"]), Is.True, json.ToJsonString());
            }
        });
    }

    /// <summary>
    /// An empty user group alias is a 400, and nothing is stored.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_EmptyUserGroupAlias_Returns400()
    {
        await this.SignInAsync("dtrGroupEmpty");
        IContentType type = await this.CreateTypeAsync("dtrGroupEmpty");
        string property = type.PropertyTypes.Single().Key.ToString();
        JsonNode body = Body();
        body["rules"]!["properties"]![property] = new JsonObject { ["hideForGroups"] = new JsonArray(string.Empty) };

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, body);

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.That(json["detail"]!.GetValue<string>(), Does.Contain("user group alias"));
        Assert.That(await this.IsStoredAsync(type.Key), Is.False);
    }

    /// <summary>
    /// Null sections are read as absent, not stored as null.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_NullSections_AreLeftOut()
    {
        await this.SignInAsync("dtrNulls");
        IContentType type = await this.CreateTypeAsync("dtrNulls");
        string property = type.PropertyTypes.Single().Key.ToString();
        var body = new JsonObject
        {
            ["rules"] = new JsonObject
            {
                ["document"] = null,
                ["properties"] = new JsonObject { [property] = null },
                ["containers"] = null,
                ["futureSection"] = true,
            },
        };

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, body);

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.Multiple(() =>
        {
            Assert.That(json["rules"]!["document"]!.AsObject(), Is.Empty);
            Assert.That(json["rules"]!["properties"]!.AsObject(), Is.Empty);
            Assert.That(json["rules"]!["containers"]!.AsObject(), Is.Empty);
        });
    }

    /// <summary>
    /// The response of a write shows what is stored: a set with only empty sections is not.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Put_OnlyEmptySections_ReturnsTheStoredEmptySet()
    {
        await this.SignInAsync("dtrEmptySections");
        IContentType type = await this.CreateTypeAsync("dtrEmptySections");
        JsonNode body = Body();
        body["rules"]!["document"] = new JsonObject();
        body["rules"]!["properties"]![type.PropertyTypes.Single().Key.ToString()] = new JsonObject();

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, body);

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.That(json["rules"]!["properties"]!.AsObject(), Is.Empty);
    }

    /// <summary>
    /// A prevent rule that is saved is read back and applies to content of the type.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Prevent_rules_are_saved_and_returned()
    {
        await this.SignInAsync("dtrPrevent");
        IContentType type = await this.CreateTypeAsync("dtrPrevent");
        JsonNode body = Body();
        body["rules"]!["document"] = new JsonObject { ["preventDelete"] = true };

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, body);
        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");
        EffectiveRules effective = (await this.GetRequiredService<IDocTypeRulesService>()
            .GetEffectiveAsync([type.Key], [], CancellationToken.None)).Single();

        JsonNode saved = await ReadJsonAsync(put, HttpStatusCode.OK);
        JsonNode read = await ReadJsonAsync(get, HttpStatusCode.OK);
        var expected = new JsonObject { ["preventDelete"] = true };
        Assert.Multiple(() =>
        {
            Assert.That(JsonNode.DeepEquals(saved["rules"]!["document"], expected), Is.True, saved.ToJsonString());
            Assert.That(JsonNode.DeepEquals(read["rules"]!["document"], expected), Is.True, read.ToJsonString());
            Assert.That(effective.Document.PreventDelete, Is.True);
            Assert.That(effective.Document.PreventUnpublish, Is.False);
        });
    }

    /// <summary>
    /// An element type cannot have a prevent rule.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Prevent_rules_on_an_element_type_are_rejected()
    {
        await this.SignInAsync("dtrPreventElement");
        IContentType type = await this.CreateTypeAsync("dtrPreventElement");
        type.IsElement = true;
        var update = await this.GetRequiredService<IContentTypeService>().UpdateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(update.Success, Is.True, update.Result.ToString());
        JsonNode body = Body();
        body["rules"]!["document"] = new JsonObject { ["preventUnpublish"] = true };

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, body);

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.That(json["detail"]!.GetValue<string>(), Does.Contain("element type"));
        Assert.That(await this.IsStoredAsync(type.Key), Is.False);
    }

    /// <summary>
    /// The OpenAPI document does not require the prevent rules: one that is off is left out of requests and responses.
    /// </summary>
    [Test]
    public void Prevent_rules_are_optional_in_the_openapi_document()
    {
        OpenApiDocument document = this.GetRequiredService<ISwaggerProvider>().GetSwagger(DocTypeRulesConstants.ApiName);

        IOpenApiSchema schema = document.Components!.Schemas!["DocumentRulesModel"];
        Assert.Multiple(() =>
        {
            Assert.That(schema.Properties!.Keys, Is.SupersetOf(new[] { "preventUnpublish", "preventDelete" }));
            Assert.That(schema.Required ?? new HashSet<string>(), Has.No.Member("preventUnpublish").And.No.Member("preventDelete"));
        });
    }

    /// <summary>
    /// A hide rule that is saved is read back and is part of the effective rules of the type.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Hide_rules_are_saved_and_returned()
    {
        await this.SignInAsync("dtrHide");
        IContentType type = await this.CreateTypeAsync("dtrHide");
        JsonNode body = Body();
        body["rules"]!["document"] = new JsonObject { ["hideLinks"] = true };

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, body);
        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");
        EffectiveRules effective = (await this.GetRequiredService<IDocTypeRulesService>()
            .GetEffectiveAsync([type.Key], [], CancellationToken.None)).Single();

        JsonNode saved = await ReadJsonAsync(put, HttpStatusCode.OK);
        JsonNode read = await ReadJsonAsync(get, HttpStatusCode.OK);
        var expected = new JsonObject { ["hideLinks"] = true };
        Assert.Multiple(() =>
        {
            Assert.That(JsonNode.DeepEquals(saved["rules"]!["document"], expected), Is.True, saved.ToJsonString());
            Assert.That(JsonNode.DeepEquals(read["rules"]!["document"], expected), Is.True, read.ToJsonString());
            Assert.That(effective.Document.HideLinks, Is.True);
            Assert.That(effective.Document.HidePreview, Is.False);
        });
    }

    /// <summary>
    /// An element type cannot have a hide rule.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Hide_rules_on_an_element_type_are_rejected()
    {
        await this.SignInAsync("dtrHideElement");
        IContentType type = await this.CreateTypeAsync("dtrHideElement");
        type.IsElement = true;
        var update = await this.GetRequiredService<IContentTypeService>().UpdateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(update.Success, Is.True, update.Result.ToString());
        JsonNode body = Body();
        body["rules"]!["document"] = new JsonObject { ["hidePreview"] = true };

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, body);

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.That(json["detail"]!.GetValue<string>(), Does.Contain("element type"));
        Assert.That(await this.IsStoredAsync(type.Key), Is.False);
    }

    /// <summary>
    /// The OpenAPI document does not require the hide rules: one that is off is left out of requests and responses.
    /// </summary>
    [Test]
    public void Hide_rules_are_optional_in_the_openapi_document()
    {
        OpenApiDocument document = this.GetRequiredService<ISwaggerProvider>().GetSwagger(DocTypeRulesConstants.ApiName);

        IOpenApiSchema schema = document.Components!.Schemas!["DocumentRulesModel"];
        Assert.Multiple(() =>
        {
            Assert.That(schema.Properties!.Keys, Is.SupersetOf(new[] { "hidePreview", "hideLinks" }));
            Assert.That(schema.Required ?? new HashSet<string>(), Has.No.Member("hidePreview").And.No.Member("hideLinks"));
        });
    }

    /// <summary>
    /// A creation restriction that is saved is read back, with a boundary type given twice stored once.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Creation_is_saved_and_returned()
    {
        await this.SignInAsync("dtrCreation");
        IContentType boundary = await this.CreateTypeAsync("dtrCreationSite");
        IContentType type = await this.CreateTypeAsync("dtrCreation");
        JsonNode body = Body();
        body["rules"]!["document"] = new JsonObject
        {
            ["creation"] = Creation("onceUnderAncestor", boundary.Key, boundary.Key),
        };

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, body);
        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");
        EffectiveRules effective = (await this.GetRequiredService<IDocTypeRulesService>()
            .GetEffectiveAsync([type.Key], [], CancellationToken.None)).Single();

        JsonNode saved = await ReadJsonAsync(put, HttpStatusCode.OK);
        JsonNode read = await ReadJsonAsync(get, HttpStatusCode.OK);
        var expected = new JsonObject { ["creation"] = Creation("onceUnderAncestor", boundary.Key) };
        Assert.Multiple(() =>
        {
            Assert.That(JsonNode.DeepEquals(saved["rules"]!["document"], expected), Is.True, saved.ToJsonString());
            Assert.That(JsonNode.DeepEquals(read["rules"]!["document"], expected), Is.True, read.ToJsonString());
            Assert.That(effective.Document.Creation!.Mode, Is.EqualTo(CreationMode.OnceUnderAncestor));
        });
    }

    /// <summary>
    /// A restriction that does not hold together is a 400 with its own message, and nothing is stored.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="boundary">Which boundary type is sent.</param>
    /// <param name="error">The message; <c>{0}</c> is the key of the boundary type.</param>
    /// <returns>A task.</returns>
    [TestCase("onceUnderAncestor", "none", "Once under an ancestor needs at least one boundary document type.")]
    [TestCase("onceInCms", "page", "Boundary document types can only be set with once under an ancestor.")]
    [TestCase("onceUnderAncestor", "unknown", "The boundary document type {0} does not exist.")]
    [TestCase("onceUnderAncestor", "element", "The boundary document type {0} is an element type.")]
    public async Task Invalid_creation_is_rejected(string mode, string boundary, string error)
    {
        await this.SignInAsync($"dtrCreationBad{boundary}");
        IContentType type = await this.CreateTypeAsync($"dtrCreationBad{boundary}");
        Guid? key = boundary switch
        {
            "page" => type.Key,
            "unknown" => Guid.NewGuid(),
            "element" => (await this.CreateElementTypeAsync("dtrCreationBlock")).Key,
            _ => null,
        };
        JsonNode body = Body();
        body["rules"]!["document"] = new JsonObject { ["creation"] = key is { } one ? Creation(mode, one) : Creation(mode) };

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, body);

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.That(json["detail"]!.GetValue<string>(), Is.EqualTo(string.Format(CultureInfo.InvariantCulture, error, key)));
        Assert.That(await this.IsStoredAsync(type.Key), Is.False);
    }

    /// <summary>
    /// A mode that is not one of the three names, or no mode, is a 400 and nothing is stored.
    /// </summary>
    /// <param name="index">The number of the case, for the names.</param>
    /// <param name="creation">The restriction that is sent.</param>
    /// <returns>A task.</returns>
    [TestCase(1, """{"mode":"twiceInCms"}""")]
    [TestCase(2, """{"mode":0}""")]
    [TestCase(3, "{}")]
    public async Task Unknown_creation_mode_is_rejected(int index, string creation)
    {
        await this.SignInAsync($"dtrCreationMode{index}");
        IContentType type = await this.CreateTypeAsync($"dtrCreationMode{index}");
        JsonNode body = Body();
        body["rules"]!["document"] = new JsonObject { ["creation"] = JsonNode.Parse(creation) };

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, body);

        await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.That(await this.IsStoredAsync(type.Key), Is.False);
    }

    /// <summary>
    /// An element type cannot have a creation restriction.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Creation_on_an_element_type_is_rejected()
    {
        await this.SignInAsync("dtrCreationElement");
        IContentType type = await this.CreateElementTypeAsync("dtrCreationElement");
        JsonNode body = Body();
        body["rules"]!["document"] = new JsonObject { ["creation"] = Creation("onceInCms") };

        using HttpResponseMessage response = await this.PutRulesAsync(type.Key, body);

        JsonNode json = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.That(json["detail"]!.GetValue<string>(), Does.Contain("element type"));
        Assert.That(await this.IsStoredAsync(type.Key), Is.False);
    }

    /// <summary>
    /// The OpenAPI document requires neither the restriction nor its boundary types, but does require the mode, which
    /// is one of the three names.
    /// </summary>
    [Test]
    public void Creation_is_optional_in_the_openapi_document()
    {
        OpenApiDocument document = this.GetRequiredService<ISwaggerProvider>().GetSwagger(DocTypeRulesConstants.ApiName);

        IOpenApiSchema rules = document.Components!.Schemas!["DocumentRulesModel"];
        IOpenApiSchema creation = document.Components.Schemas["CreationRestrictionModel"];
        IOpenApiSchema mode = document.Components.Schemas["CreationMode"];
        Assert.Multiple(() =>
        {
            Assert.That(rules.Properties!.Keys, Has.Member("creation"));
            Assert.That(rules.Required ?? new HashSet<string>(), Has.No.Member("creation"));
            Assert.That(creation.Required, Has.Member("mode").And.No.Member("boundaryTypes"));
            Assert.That(
                mode.Enum!.Select(value => value.GetValue<string>()),
                Is.EqualTo(new[] { "onceInCms", "onceUnderParent", "onceUnderAncestor" }));
        });
    }

    /// <summary>
    /// What exists only in the effective rules is neither stored nor returned with the stored rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_ReturnsNoCanHide()
    {
        await this.SignInAsync("dtrNoCanHide");
        IContentType type = await this.CreateTypeAsync("dtrNoCanHide");
        IPropertyType property = type.PropertyTypes.Single();
        property.Mandatory = true;
        var update = await this.GetRequiredService<IContentTypeService>().UpdateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(update.Success, Is.True, update.Result.ToString());
        JsonNode body = Body();
        body["rules"]!["properties"]![property.Key.ToString()] = new JsonObject { ["marker"] = true, ["canHide"] = true };

        using HttpResponseMessage put = await this.PutRulesAsync(type.Key, body);
        using HttpResponseMessage get = await this.GetAsync($"/document-type/{type.Key}");

        JsonNode saved = await ReadJsonAsync(put, HttpStatusCode.OK);
        JsonNode read = await ReadJsonAsync(get, HttpStatusCode.OK);
        var expected = new JsonObject { [property.Key.ToString()] = new JsonObject { ["marker"] = true } };
        Assert.Multiple(() =>
        {
            Assert.That(JsonNode.DeepEquals(saved["rules"]!["properties"], expected), Is.True, saved.ToJsonString());
            Assert.That(JsonNode.DeepEquals(read["rules"]!["properties"], expected), Is.True, read.ToJsonString());
        });
    }

    /// <summary>
    /// The OpenAPI document requires no member of a section, and only the effective property rules have <c>canHide</c>.
    /// </summary>
    [Test]
    public void The_sections_are_optional_in_the_openapi_document()
    {
        OpenApiDocument document = this.GetRequiredService<ISwaggerProvider>().GetSwagger(DocTypeRulesConstants.ApiName);
        string[] sections =
        [
            "DocumentRulesModel", "PropertyRulesModel", "ContainerRulesModel", "EffectivePropertyRulesModel", "EffectiveContainerRulesModel",
        ];

        Assert.Multiple(() =>
        {
            foreach (string section in sections)
            {
                IOpenApiSchema schema = document.Components!.Schemas![section];
                Assert.That(schema.Required ?? new HashSet<string>(), Is.Empty, section);
                Assert.That(
                    schema.Properties?.ContainsKey("canHide") ?? false,
                    Is.EqualTo(section == "EffectivePropertyRulesModel"),
                    section);
            }
        });
    }

    /// <summary>
    /// The effective rules leave <c>hidden</c> and <c>readOnly</c> out when off, so the OpenAPI document does not require
    /// them.
    /// </summary>
    [Test]
    public void Hidden_and_readOnly_are_optional_in_the_openapi_document()
    {
        OpenApiDocument document = this.GetRequiredService<ISwaggerProvider>().GetSwagger(DocTypeRulesConstants.ApiName);
        IOpenApiSchema property = document.Components!.Schemas!["EffectivePropertyRulesModel"];
        IOpenApiSchema container = document.Components.Schemas["EffectiveContainerRulesModel"];

        Assert.Multiple(() =>
        {
            Assert.That(property.Properties!.Keys, Is.SupersetOf(new[] { "hidden", "readOnly" }));
            Assert.That(container.Properties!.Keys, Has.Member("hidden"));
            Assert.That(property.Required ?? new HashSet<string>(), Has.No.Member("hidden").And.No.Member("readOnly"));
            Assert.That(container.Required ?? new HashSet<string>(), Has.No.Member("hidden").And.No.Member("readOnly"));
        });
    }

    /// <summary>
    /// Every model with a member that is left out when off has it optional in the OpenAPI document. A model that is
    /// missing from the list of the document filter fails here.
    /// </summary>
    [Test]
    public void Members_that_are_left_out_when_off_are_optional_in_the_openapi_document()
    {
        OpenApiDocument document = this.GetRequiredService<ISwaggerProvider>().GetSwagger(DocTypeRulesConstants.ApiName);
        var members = typeof(RuleSetModel).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(RuleSetModel).Namespace)
            .SelectMany(type => type.GetProperties()
                .Where(p => p.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition == JsonIgnoreCondition.WhenWritingDefault)
                .Select(p => (Model: type.Name, Member: JsonNamingPolicy.CamelCase.ConvertName(p.Name))))
            .ToArray();

        Assert.That(members, Is.Not.Empty);
        Assert.Multiple(() =>
        {
            foreach ((string model, string member) in members)
            {
                IOpenApiSchema schema = document.Components!.Schemas![model];
                Assert.That(schema.Required ?? new HashSet<string>(), Has.No.Member(member), model);
            }
        });
    }

    private static JsonObject Creation(string mode, params Guid[] boundaryTypes)
    {
        var creation = new JsonObject { ["mode"] = mode };
        if (boundaryTypes.Length > 0)
        {
            creation["boundaryTypes"] = new JsonArray([.. boundaryTypes.Select(key => (JsonNode)key.ToString())]);
        }

        return creation;
    }

    private async Task<IContentType> CreateElementTypeAsync(string alias)
    {
        IContentType type = await this.CreateTypeAsync(alias);
        type.IsElement = true;
        var update = await this.GetRequiredService<IContentTypeService>().UpdateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(update.Success, Is.True, update.Result.ToString());
        return type;
    }

    private static JsonNode Body() => new JsonObject
    {
        ["rules"] = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["document"] = new JsonObject { ["marker"] = true },
            ["properties"] = new JsonObject(),
            ["containers"] = new JsonObject(),
        },
    };

    private Task SignInAsync(string groupAlias) => this.AuthenticateInNewGroupAsync(Constants.Applications.Settings, groupAlias);

    private async Task<bool> IsStoredAsync(Guid key)
    {
        await using DocTypeRulesDbContext dbContext =
            await this.GetRequiredService<IDbContextFactory<DocTypeRulesDbContext>>().CreateDbContextAsync();
        return await dbContext.Records.AnyAsync(r => r.DocumentTypeKey == key);
    }
}
