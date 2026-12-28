// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Collections.Frozen;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Reads the rules that <see cref="ConditionalMandatoryValidationService"/> enforces, and keeps them, because Umbraco
/// validates a page several times per publish. Rules that cannot be read make nothing mandatory.
/// </summary>
/// <remarks>
/// Whether the site has such a rule at all is kept for as long as the rules cache is not cleared, which happens on every
/// server when rules change, so that a site without one pays nothing per page. The rules of a type are kept until any
/// rules or any content type change, because they depend on both, and on those of the compositions, and never for more
/// than a few minutes. Only the conditions are kept: they are the same for everyone, and the other effective rules are not.
/// </remarks>
/// <param name="service">The rules service; lazy, because it depends on services that depend on property editors.</param>
/// <param name="store">The rules store.</param>
/// <param name="cache">The rules cache; its generation tells whether what is kept is still current.</param>
/// <param name="contentTypes">Counts the changes of document types; its generation tells the same.</param>
/// <param name="runtimeState">Umbraco's runtime level and the reason for it.</param>
/// <param name="startup">Tells whether Umbraco's start-up is done.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class ConditionalMandatoryRules(
    Lazy<IDocTypeRulesService> service,
    IDocTypeRulesStore store,
    DocTypeRulesCache cache,
    ContentTypeChanges contentTypes,
    IRuntimeState runtimeState,
    RulesStartupState startup,
    TimeProvider time,
    ILogger<ConditionalMandatoryRules> logger)
{
    // A failure is not retried and not logged again for this long: every page of a large publish would do both.
    private static readonly TimeSpan FailureIsKept = TimeSpan.FromSeconds(30);

    // Bounds how long a change counts for nothing that was not announced: a transaction that is rolled back after a page was
    // validated in it, or a type that Umbraco itself still had in its cache.
    private static readonly TimeSpan TypesAreKept = TimeSpan.FromMinutes(5);

    // One reference each, so concurrent calls never see the generation of one read with the answer of another.
    private volatile Snapshot? snapshot;
    private volatile KeptTypes? keptTypes;

    /// <summary>
    /// Answers whether any document type of the site has a stored "mandatory when" rule. Without one there is nothing to
    /// check, not even in the blocks of a page.
    /// </summary>
    /// <returns>Whether there is a rule; false while Umbraco starts and when the rules cannot be read.</returns>
    public bool IsAnyStored() => !startup.IsStarting(runtimeState) && this.ReadIsAnyStored() is true;

    /// <summary>
    /// Gets the conditions of the properties of a document type that a rule can make mandatory.
    /// </summary>
    /// <param name="contentTypeKey">The key of the document type or element type.</param>
    /// <returns>The rules by property type key; empty while Umbraco starts and when they cannot be read.</returns>
    public IReadOnlyDictionary<Guid, EffectivePropertyRules> Get(Guid contentTypeKey)
    {
        this.TryGet(contentTypeKey, out IReadOnlyDictionary<Guid, EffectivePropertyRules> rules);
        return rules;
    }

    /// <summary>
    /// Does what <see cref="Get"/> does, and tells whether the rules could be read.
    /// </summary>
    /// <param name="contentTypeKey">The key of the document type or element type.</param>
    /// <param name="found">
    /// The rules by property type key, with the conditions only; empty while Umbraco starts and when they cannot be read.
    /// </param>
    /// <returns>False when the rules cannot be read, which is logged.</returns>
    public bool TryGet(Guid contentTypeKey, out IReadOnlyDictionary<Guid, EffectivePropertyRules> found)
    {
        found = FrozenDictionary<Guid, EffectivePropertyRules>.Empty;

        // Package migrations can publish content before the rules table is there.
        if (startup.IsStarting(runtimeState))
        {
            return true;
        }

        if (this.ReadIsAnyStored() is not { } anyStored)
        {
            return false;
        }

        if (!anyStored)
        {
            return true;
        }

        // Taken before the read: after a change during the read, the answer is kept with what is dropped.
        KeptTypes kept = this.CurrentTypes();
        if (kept.Rules.TryGetValue(contentTypeKey, out IReadOnlyDictionary<Guid, EffectivePropertyRules>? rules))
        {
            found = rules;
            return true;
        }

        if (kept.FailedAt.TryGetValue(contentTypeKey, out long failedAt) && this.IsRecent(failedAt))
        {
            return false;
        }

        try
        {
            found = this.ReadType(contentTypeKey);
            kept.Rules[contentTypeKey] = found;
            return true;
        }
        catch (Exception ex)
        {
            kept.FailedAt[contentTypeKey] = time.GetTimestamp();
            logger.LogError(
                ex,
                "Doctype Rules: the rules of document type {DocumentTypeKey} cannot be read, so no property is mandatory through \"mandatory when\". They are read again after {Seconds} seconds.",
                contentTypeKey,
                FailureIsKept.TotalSeconds);
            return false;
        }
    }

    // Umbraco's validation is synchronous. Without user groups, and only the conditions: what is kept must not depend on
    // the user.
    private Dictionary<Guid, EffectivePropertyRules> ReadType(Guid contentTypeKey) =>
        service.Value.GetEffectiveAsync([contentTypeKey], [], CancellationToken.None).GetAwaiter().GetResult()
            .SelectMany(rules => rules.Properties)
            .Where(pair => pair.Value.MandatoryWhen is { Count: > 0 })
            .ToDictionary(
                pair => pair.Key,
                pair => new EffectivePropertyRules { MandatoryWhen = pair.Value.MandatoryWhen, ShowWhen = pair.Value.ShowWhen });

    private KeptTypes CurrentTypes()
    {
        long rulesGeneration = cache.Generation;
        long typesGeneration = contentTypes.Generation;
        KeptTypes? kept = this.keptTypes;
        if (kept?.RulesGeneration != rulesGeneration
            || kept.TypesGeneration != typesGeneration
            || time.GetElapsedTime(kept.Since) >= TypesAreKept)
        {
            kept = new KeptTypes(rulesGeneration, typesGeneration, time.GetTimestamp());
            this.keptTypes = kept;
        }

        return kept;
    }

    // Null when the rules cannot be read.
    private bool? ReadIsAnyStored()
    {
        // Taken before the read: a change during the read makes the next call read again.
        long generation = cache.Generation;
        Snapshot? kept = this.snapshot;
        if (kept?.Generation == generation && (kept.AnyStored is not null || this.IsRecent(kept.ReadAt)))
        {
            return kept.AnyStored;
        }

        bool? anyStored = null;
        try
        {
            IReadOnlyDictionary<Guid, DocTypeRuleSet?> all = store.GetAllAsync(CancellationToken.None).GetAwaiter().GetResult();
            foreach (Guid key in all.Where(pair => pair.Value is null).Select(pair => pair.Key))
            {
                logger.LogError(
                    "Doctype Rules: the stored rules of document type {DocumentTypeKey} cannot be read, so none of its properties is mandatory through \"mandatory when\".",
                    key);
            }

            anyStored = all.Values.Any(rules => rules?.Properties.Values.Any(section => section.MandatoryWhen is { Count: > 0 }) is true);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Doctype Rules: the stored rules cannot be read, so no property is mandatory through \"mandatory when\". They are read again after {Seconds} seconds.",
                FailureIsKept.TotalSeconds);
        }

        this.snapshot = new Snapshot(generation, anyStored, time.GetTimestamp());
        return anyStored;
    }

    private bool IsRecent(long timestamp) => time.GetElapsedTime(timestamp) < FailureIsKept;

    // Without an answer when the rules could not be read.
    private sealed record Snapshot(long Generation, bool? AnyStored, long ReadAt);

    private sealed record KeptTypes(long RulesGeneration, long TypesGeneration, long Since)
    {
        public ConcurrentDictionary<Guid, IReadOnlyDictionary<Guid, EffectivePropertyRules>> Rules { get; } = [];

        public ConcurrentDictionary<Guid, long> FailedAt { get; } = [];
    }
}
