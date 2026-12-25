// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Moq;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Rules;

/// <summary>
/// Tests for <see cref="DocTypeRulesCacheRefresher"/>.
/// </summary>
internal sealed class DocTypeRulesCacheRefresherTests
{
    /// <summary>
    /// A payload removes its document type from the cache and leaves the others.
    /// </summary>
    [Test]
    public void RefreshInternal_removes_only_the_payload_keys()
    {
        var appCaches = new AppCaches(new ObjectCacheAppCache(), NoAppCache.Instance, new IsolatedCaches(_ => NoAppCache.Instance));
        var cache = new DocTypeRulesCache(appCaches);
        var changed = Guid.NewGuid();
        var other = Guid.NewGuid();
        cache.Set(changed, "{}", cache.Generation);
        cache.Set(other, "{}", cache.Generation);
        var refresher = new DocTypeRulesCacheRefresher(
            appCaches,
            Mock.Of<IJsonSerializer>(),
            Mock.Of<IEventAggregator>(),
            Mock.Of<ICacheRefresherNotificationFactory>(),
            cache);
        Assert.That(cache.TryGet(changed, out _), Is.True);

        refresher.RefreshInternal([new DocTypeRulesCachePayload(changed)]);

        Assert.Multiple(() =>
        {
            Assert.That(cache.TryGet(changed, out _), Is.False);
            Assert.That(cache.TryGet(other, out _), Is.True);
        });
    }
}
