// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Tests the endpoint that lists the document types with a protection rule.
/// </summary>
[TestFixture]
internal sealed class ProtectedTypesApiTests : RulesApiTestBase<GetProtectedTypesController>
{
    private const string Path = "/protected-types";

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
    /// A user without the Content section gets 403.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task SettingsUser_Returns403()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Settings, "dtrProtectedSettings");

        using HttpResponseMessage response = await this.GetAsync(Path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    /// <summary>
    /// Each rule lists the document types that have it, and a rule that is switched off is gone from the next answer.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ReturnsTheTypesPerRule()
    {
        await this.AuthenticateInNewGroupAsync(Constants.Applications.Content, "dtrProtectedTypes");
        IContentType unpublish = await this.CreateTypeAsync("dtrKeep");
        IContentType delete = await this.CreateTypeAsync("dtrStay");
        await this.CreateTypeAsync("dtrFree");
        await this.SaveRulesAsync(unpublish, new DocumentRules { PreventUnpublish = true });
        await this.SaveRulesAsync(delete, new DocumentRules { PreventDelete = true });

        using HttpResponseMessage first = await this.GetAsync(Path);
        JsonNode with = await ReadJsonAsync(first, HttpStatusCode.OK);
        await this.SaveRulesAsync(unpublish, new DocumentRules());
        await this.SaveRulesAsync(delete, new DocumentRules());
        using HttpResponseMessage second = await this.GetAsync(Path);
        JsonNode without = await ReadJsonAsync(second, HttpStatusCode.OK);

        Assert.Multiple(() =>
        {
            Assert.That(Keys(with, "preventUnpublish"), Is.EqualTo(new[] { unpublish.Key }));
            Assert.That(Keys(with, "preventDelete"), Is.EqualTo(new[] { delete.Key }));
            Assert.That(Keys(without, "preventUnpublish"), Is.Empty);
            Assert.That(Keys(without, "preventDelete"), Is.Empty);
        });
    }

    private static IEnumerable<Guid> Keys(JsonNode json, string rule) =>
        json[rule]!.AsArray().Select(key => key!.GetValue<Guid>());

    private async Task SaveRulesAsync(IContentType type, DocumentRules rules)
    {
        SaveRulesResult result = await this.GetRequiredService<IDocTypeRulesService>()
            .SaveAsync(type.Key, new DocTypeRuleSet { Document = rules }, CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', result.Errors));
    }
}
