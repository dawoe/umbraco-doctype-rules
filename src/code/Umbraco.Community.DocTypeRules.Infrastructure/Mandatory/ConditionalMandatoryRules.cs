// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Reads the rules that <see cref="ConditionalMandatoryValidationService"/> enforces. Rules that cannot be read make
/// nothing mandatory. Whether the site has such a rule at all is kept for as long as the rules cache is not cleared, which
/// happens on every server when rules change, so that a site without one pays nothing per page.
/// </summary>
/// <param name="service">The rules service; lazy, because it depends on services that depend on property editors.</param>
/// <param name="store">The rules store.</param>
/// <param name="cache">The rules cache; its generation tells whether the kept answer is still current.</param>
/// <param name="runtimeState">Umbraco's runtime level and the reason for it.</param>
/// <param name="startup">Tells whether Umbraco's start-up is done.</param>
/// <param name="logger">The logger.</param>
internal sealed class ConditionalMandatoryRules(
    Lazy<IDocTypeRulesService> service,
    IDocTypeRulesStore store,
    DocTypeRulesCache cache,
    IRuntimeState runtimeState,
    RulesStartupState startup,
    ILogger<ConditionalMandatoryRules> logger)
{
    // One reference, so concurrent calls never see the generation of one read with the answer of another.
    private volatile Snapshot? snapshot;

    /// <summary>
    /// Answers whether any document type of the site has a stored "mandatory when" rule. Without one there is nothing to
    /// check, not even in the blocks of a page.
    /// </summary>
    /// <returns>Whether there is a rule; false while Umbraco starts and when the rules cannot be read.</returns>
    public bool IsAnyStored()
    {
        if (startup.IsStarting(runtimeState))
        {
            return false;
        }

        try
        {
            return this.ReadIsAnyStored();
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Doctype Rules: the stored rules cannot be read, so no property is mandatory through \"mandatory when\".");
            return false;
        }
    }

    /// <summary>
    /// Gets the effective rules of the properties of a document type that a rule can make mandatory.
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
    /// <param name="found">The rules by property type key; empty while Umbraco starts and when they cannot be read.</param>
    /// <returns>False when the rules cannot be read, which is logged.</returns>
    public bool TryGet(Guid contentTypeKey, out IReadOnlyDictionary<Guid, EffectivePropertyRules> found)
    {
        found = FrozenDictionary<Guid, EffectivePropertyRules>.Empty;

        // Package migrations can publish content before the rules table is there.
        if (startup.IsStarting(runtimeState))
        {
            return true;
        }

        try
        {
            if (!this.ReadIsAnyStored())
            {
                return true;
            }

            // Umbraco's validation is synchronous. The rules are the same for everyone, so no user groups.
            IReadOnlyList<EffectiveRules> effective =
                service.Value.GetEffectiveAsync([contentTypeKey], [], CancellationToken.None).GetAwaiter().GetResult();
            found = effective
                .SelectMany(rules => rules.Properties)
                .Where(pair => pair.Value.MandatoryWhen is { Count: > 0 })
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Doctype Rules: the rules of document type {DocumentTypeKey} cannot be read, so no property is mandatory through \"mandatory when\".",
                contentTypeKey);
            return false;
        }
    }

    private bool ReadIsAnyStored()
    {
        // Taken before the read: a change during the read makes the next call read again.
        long generation = cache.Generation;
        Snapshot? kept = this.snapshot;
        if (kept?.Generation == generation)
        {
            return kept.AnyStored;
        }

        IReadOnlyDictionary<Guid, DocTypeRuleSet?> all = store.GetAllAsync(CancellationToken.None).GetAwaiter().GetResult();
        foreach (Guid key in all.Where(pair => pair.Value is null).Select(pair => pair.Key))
        {
            logger.LogError(
                "Doctype Rules: the stored rules of document type {DocumentTypeKey} cannot be read, so none of its properties is mandatory through \"mandatory when\".",
                key);
        }

        bool anyStored = all.Values.Any(rules => rules?.Properties.Values.Any(section => section.MandatoryWhen is { Count: > 0 }) is true);
        this.snapshot = new Snapshot(generation, anyStored);
        return anyStored;
    }

    private sealed record Snapshot(long Generation, bool AnyStored);
}
