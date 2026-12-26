// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Options;
using Swashbuckle.AspNetCore.SwaggerGen;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests;

/// <summary>
/// Smoke tests that boot Umbraco on SQLite with the package composed in.
/// </summary>
[TestFixture]
internal sealed class PackageBootTests : DocTypeRulesTestBase
{
    /// <summary>
    /// Tests that Umbraco boots to the run level.
    /// </summary>
    [Test]
    public void Umbraco_Boots_ToRunLevel()
    {
        var runtimeState = this.GetRequiredService<IRuntimeState>();

        Assert.That(runtimeState.Level, Is.EqualTo(RuntimeLevel.Run));
    }

    /// <summary>
    /// Tests that the package composers ran: the package's OpenAPI document is registered.
    /// </summary>
    [Test]
    public void Umbraco_Boots_WithThePackageOpenApiDocumentRegistered()
    {
        SwaggerGenOptions options = this.GetRequiredService<IOptions<SwaggerGenOptions>>().Value;

        Assert.That(options.SwaggerGeneratorOptions.SwaggerDocs.ContainsKey("doctype-rules"), Is.True);
    }

    /// <summary>
    /// Tests that Umbraco's type scan finds the internal cache refresher.
    /// </summary>
    [Test]
    public void Umbraco_Boots_WithTheRulesCacheRefresherRegisteredOnce()
    {
        var refreshers = this.GetRequiredService<CacheRefresherCollection>();

        Assert.That(refreshers.Count(r => r.RefresherUniqueId == DocTypeRulesCacheRefresher.UniqueId), Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that a change announced through the distributed cache clears the cached rules of the document type.
    /// </summary>
    [Test]
    public void An_announced_change_clears_the_cached_rules()
    {
        var cache = this.GetRequiredService<DocTypeRulesCache>();
        var key = Guid.NewGuid();
        cache.Set(key, null, cache.Generation);
        Assert.That(cache.TryGet(key, out _), Is.True);

        this.GetRequiredService<IRulesChangeNotifier>().Notify(key);

        Assert.That(cache.TryGet(key, out _), Is.False);
    }

    /// <summary>
    /// Tests that the payload survives the serializer that carries it to other servers.
    /// </summary>
    [Test]
    public void The_cache_payload_round_trips_through_the_umbraco_json_serializer()
    {
        var serializer = this.GetRequiredService<IJsonSerializer>();
        var payload = new DocTypeRulesCachePayload(Guid.NewGuid());

        DocTypeRulesCachePayload[]? back = serializer.Deserialize<DocTypeRulesCachePayload[]>(serializer.Serialize(new[] { payload }));

        Assert.That(back, Is.EqualTo(new[] { payload }));
    }

    /// <summary>
    /// Tests that the store can be resolved.
    /// </summary>
    [Test]
    public void Umbraco_Boots_WithTheRulesStoreRegistered()
    {
        Assert.That(this.GetRequiredService<IDocTypeRulesStore>(), Is.TypeOf<DocTypeRulesStore>());
    }
}
