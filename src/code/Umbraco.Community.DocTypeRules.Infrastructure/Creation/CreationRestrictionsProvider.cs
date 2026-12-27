// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Creation;

/// <summary>
/// The default <see cref="ICreationRestrictionsProvider"/>. It keeps one answer for as long as the rules cache is not
/// cleared, which happens on every server when rules change.
/// </summary>
/// <param name="store">The rules store.</param>
/// <param name="cache">The rules cache; its generation tells whether the kept answer is still current.</param>
/// <param name="runtimeState">Umbraco's runtime level and the reason for it.</param>
/// <param name="startup">Tells whether Umbraco's start-up is done.</param>
/// <param name="logger">The logger.</param>
internal sealed class CreationRestrictionsProvider(
    IDocTypeRulesStore store,
    DocTypeRulesCache cache,
    IRuntimeState runtimeState,
    RulesStartupState startup,
    ILogger<CreationRestrictionsProvider> logger) : ICreationRestrictionsProvider
{
    // One reference, so concurrent calls never see the generation of one read with the restrictions of another.
    private volatile Snapshot? snapshot;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, CreationRestriction>> GetAsync(CancellationToken ct)
    {
        // Taken before the read: a change during the read makes the next call read again.
        long generation = cache.Generation;
        Snapshot? kept = this.snapshot;
        if (kept?.Generation == generation)
        {
            return kept.Restrictions;
        }

        IReadOnlyDictionary<Guid, DocTypeRuleSet?> all;
        try
        {
            all = await store.GetAllAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Not kept, so the restrictions count as soon as they can be read.
            if (startup.IsStarting(runtimeState))
            {
                logger.LogWarning(ex, "Doctype Rules: the rules cannot be read while Umbraco is starting, so creating pages is not restricted yet.");
            }
            else
            {
                logger.LogError(ex, "Doctype Rules: the rules cannot be read. Creating pages is not restricted until they can.");
            }

            return FrozenDictionary<Guid, CreationRestriction>.Empty;
        }

        var restrictions = new Dictionary<Guid, CreationRestriction>();
        foreach ((Guid key, DocTypeRuleSet? rules) in all)
        {
            if (rules is null)
            {
                logger.LogError(
                    "Doctype Rules: the stored rules of document type {DocumentTypeKey} cannot be read, so creating its pages is not restricted.",
                    key);
            }
            else if (rules.Document.Creation is { } restriction)
            {
                restrictions[key] = restriction;
            }
        }

        FrozenDictionary<Guid, CreationRestriction> frozen = restrictions.ToFrozenDictionary();
        this.snapshot = new Snapshot(generation, frozen);
        return frozen;
    }

    private sealed record Snapshot(long Generation, IReadOnlyDictionary<Guid, CreationRestriction> Restrictions);
}
