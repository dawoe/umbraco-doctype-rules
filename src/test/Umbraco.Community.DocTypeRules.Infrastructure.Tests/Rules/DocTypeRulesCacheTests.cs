// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Cache;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Rules;

/// <summary>
/// Tests for <see cref="DocTypeRulesCache"/>.
/// </summary>
internal sealed class DocTypeRulesCacheTests
{
    private DocTypeRulesCache cache = null!;

    /// <summary>
    /// Creates the cache.
    /// </summary>
    [SetUp]
    public void SetUp() => this.cache = new DocTypeRulesCache(
        new AppCaches(new ObjectCacheAppCache(), NoAppCache.Instance, new IsolatedCaches(_ => NoAppCache.Instance)));

    /// <summary>
    /// "No rules stored" is cached like a value.
    /// </summary>
    [Test]
    public void The_absence_of_rules_is_cached()
    {
        var key = Guid.NewGuid();

        this.cache.Set(key, null, this.cache.Generation);

        Assert.Multiple(() =>
        {
            Assert.That(this.cache.TryGet(key, out string? json), Is.True);
            Assert.That(json, Is.Null);
        });
    }

    /// <summary>
    /// A value read before a clear is not cached after it, or it would stay stale.
    /// </summary>
    [Test]
    public void A_value_read_before_a_clear_is_not_cached()
    {
        var key = Guid.NewGuid();
        long readAt = this.cache.Generation;

        this.cache.Clear(key);
        this.cache.Set(key, "{}", readAt);

        Assert.That(this.cache.TryGet(key, out _), Is.False);
    }
}
