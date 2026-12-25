// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Cache;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// The cached stored JSON per document type, including that a document type has none. It holds the JSON rather than
/// the set, so every reader gets its own instance.
/// </summary>
/// <param name="appCaches">The app caches.</param>
internal sealed class DocTypeRulesCache(AppCaches appCaches)
{
    private const string KeyPrefix = "DocTypeRules.";

    private readonly Lock gate = new();
    private long generation;

    /// <summary>
    /// Gets the number of clears so far. Take it before reading the database and pass it to <see cref="Set"/>.
    /// </summary>
    public long Generation => Interlocked.Read(ref this.generation);

    /// <summary>
    /// Gets the cached value of a document type.
    /// </summary>
    /// <param name="documentTypeKey">The key of the document type.</param>
    /// <param name="json">The stored JSON, or null when the document type has no rules.</param>
    /// <returns>Whether the document type is cached.</returns>
    public bool TryGet(Guid documentTypeKey, out string? json)
    {
        var entry = appCaches.RuntimeCache.Get(CacheKey(documentTypeKey)) as Entry;
        json = entry?.Json;
        return entry is not null;
    }

    /// <summary>
    /// Caches what was read from the database, unless something was cleared since the read started: the value may then
    /// predate a change.
    /// </summary>
    /// <param name="documentTypeKey">The key of the document type.</param>
    /// <param name="json">The stored JSON, or null when the document type has no rules.</param>
    /// <param name="readAtGeneration">The <see cref="Generation"/> from before the read.</param>
    public void Set(Guid documentTypeKey, string? json, long readAtGeneration)
    {
        lock (this.gate)
        {
            if (this.generation == readAtGeneration)
            {
                // The runtime cache does not store null, so "no rules" is an entry without JSON.
                var entry = new Entry(json);
                appCaches.RuntimeCache.Insert(CacheKey(documentTypeKey), () => entry);
            }
        }
    }

    /// <summary>
    /// Removes a document type from the cache.
    /// </summary>
    /// <param name="documentTypeKey">The key of the document type.</param>
    public void Clear(Guid documentTypeKey)
    {
        lock (this.gate)
        {
            Interlocked.Increment(ref this.generation);
            appCaches.RuntimeCache.Clear(CacheKey(documentTypeKey));
        }
    }

    private static string CacheKey(Guid documentTypeKey) => KeyPrefix + documentTypeKey;

    private sealed record Entry(string? Json);
}
