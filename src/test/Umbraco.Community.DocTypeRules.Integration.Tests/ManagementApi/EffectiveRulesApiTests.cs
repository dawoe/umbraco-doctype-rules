// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Tests the endpoint that reads the rules that apply to content.
/// </summary>
[TestFixture]
internal sealed class EffectiveRulesApiTests : RulesApiTestBase<GetEffectiveRulesController>
{
    /// <summary>
    /// An anonymous caller gets 401.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Anonymous_Returns401()
    {
        using HttpResponseMessage response = await this.GetAsync(Query(Guid.NewGuid()));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    /// <summary>
    /// A user without the Content section gets 403.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SettingsUser_Returns403()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Settings, "dtrEffectiveSettings");

        using HttpResponseMessage response = await this.GetAsync(Query(Guid.NewGuid()));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    /// <summary>
    /// One document type gives its own rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task OneKey_ReturnsItsRules()
    {
        await this.SignInAsync("dtrEffectiveOne");
        IContentType type = await this.CreateTypeAsync("dtrOne");
        await this.SaveRulesAsync(type);

        using HttpResponseMessage response = await this.GetAsync(Query(type.Key));

        JsonNode item = (await ReadJsonAsync(response, HttpStatusCode.OK))["items"]!.AsArray().Single()!;
        Assert.Multiple(() =>
        {
            Assert.That(item["documentTypeKey"]!.GetValue<Guid>(), Is.EqualTo(type.Key));
            Assert.That(item["document"]!["marker"]!.GetValue<bool>(), Is.True);
            Assert.That(item["properties"]!.AsObject().Select(p => p.Key), Is.EquivalentTo(new[] { type.PropertyTypes.Single().Key.ToString() }));
            Assert.That(item["containers"]!.AsObject().Select(p => p.Key), Is.EquivalentTo(new[] { type.PropertyGroups.Single().Key.ToString() }));
        });
    }

    /// <summary>
    /// Several document types each give an item, and an unknown key is left out.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TwoKeysAndAnUnknownKey_ReturnsTheKnownOnes()
    {
        await this.SignInAsync("dtrEffectiveTwo");
        IContentType first = await this.CreateTypeAsync("dtrFirst");
        IContentType second = await this.CreateTypeAsync("dtrSecond");

        using HttpResponseMessage response = await this.GetAsync(Query(first.Key, Guid.NewGuid(), second.Key));

        JsonArray items = (await ReadJsonAsync(response, HttpStatusCode.OK))["items"]!.AsArray();
        Assert.That(items.Select(i => i!["documentTypeKey"]!.GetValue<Guid>()), Is.EqualTo(new[] { first.Key, second.Key }));
    }

    /// <summary>
    /// The property rules of a composition apply to the types that use it.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TypeWithComposition_ReturnsTheCompositionsProperties()
    {
        await this.SignInAsync("dtrEffectiveComposition");
        IContentType composition = await this.CreateTypeAsync("dtrComposition");
        IContentType type = await this.CreateTypeAsync("dtrComposed", composition);
        await this.SaveRulesAsync(composition);

        using HttpResponseMessage response = await this.GetAsync(Query(type.Key));

        JsonNode item = (await ReadJsonAsync(response, HttpStatusCode.OK))["items"]!.AsArray().Single()!;
        Assert.That(item["properties"]!.AsObject().Select(p => p.Key), Is.EquivalentTo(new[] { composition.PropertyTypes.Single().Key.ToString() }));
    }

    /// <summary>
    /// Without keys there are no items.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NoKeys_ReturnsNoItems()
    {
        await this.SignInAsync("dtrEffectiveNone");

        // A document type exists that was not asked for; it must not show up.
        await this.CreateTypeAsync("dtrNotAskedFor");

        using HttpResponseMessage response = await this.GetAsync("/effective");

        Assert.That((await ReadJsonAsync(response, HttpStatusCode.OK))["items"]!.AsArray(), Is.Empty);
    }

    /// <summary>
    /// At most 40 keys are accepted, so the URL stays short enough for a server with default limits.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task MoreThan40Keys_Returns400()
    {
        await this.SignInAsync("dtrEffectiveMany");
        Guid[] keys = [.. Enumerable.Range(0, 41).Select(_ => Guid.NewGuid())];

        using HttpResponseMessage allowed = await this.GetAsync(Query(keys[..40]));
        using HttpResponseMessage tooMany = await this.GetAsync(Query(keys));

        await ReadJsonAsync(allowed, HttpStatusCode.OK);
        JsonNode json = await ReadJsonAsync(tooMany, HttpStatusCode.BadRequest);
        Assert.That(json["detail"]!.GetValue<string>(), Does.Contain("40"));
    }

    private static string Query(params Guid[] keys) => "/effective?" + string.Join('&', keys.Select(k => $"key={k}"));

    private Task SignInAsync(string groupAlias) => this.AuthenticateInNewGroupAsync(Constants.Applications.Content, groupAlias);

    private async Task SaveRulesAsync(IContentType type)
    {
        Dictionary<string, JsonElement> marker = new() { ["marker"] = JsonSerializer.SerializeToElement(true) };
        var rules = new DocTypeRuleSet
        {
            Document = new() { Extra = marker },
            Properties = type.PropertyTypes.ToDictionary(p => p.Key, _ => new PropertyRules { Extra = marker }),
            Containers = type.PropertyGroups.ToDictionary(g => g.Key, _ => new ContainerRules { Extra = marker }),
        };

        SaveRulesResult result = await this.GetRequiredService<IDocTypeRulesService>().SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', result.Errors));
    }
}
