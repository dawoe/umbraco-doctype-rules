// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Protection;

/// <summary>
/// The default <see cref="IProtectedTypesProvider"/>. It keeps one answer for as long as the rules cache is not
/// cleared, which happens on every server when rules change.
/// </summary>
/// <param name="store">The rules store.</param>
/// <param name="cache">The rules cache; its generation tells whether the kept answer is still current.</param>
/// <param name="runtimeState">Umbraco's runtime level and the reason for it.</param>
/// <param name="startup">Tells whether Umbraco's start-up is done.</param>
/// <param name="logger">The logger.</param>
internal sealed class ProtectedTypesProvider(
    IDocTypeRulesStore store,
    DocTypeRulesCache cache,
    IRuntimeState runtimeState,
    RulesStartupState startup,
    ILogger<ProtectedTypesProvider> logger) : IProtectedTypesProvider
{
    // One reference, so concurrent calls never see the generation of one read with the types of another.
    private volatile Snapshot? snapshot;

    /// <inheritdoc />
    public async Task<ProtectedTypes> GetAsync(CancellationToken ct)
    {
        // Taken before the read: a change during the read makes the next call read again.
        long generation = cache.Generation;
        Snapshot? kept = this.snapshot;
        if (kept?.Generation == generation)
        {
            return kept.Types;
        }

        IReadOnlyDictionary<Guid, DocTypeRuleSet?> all;
        try
        {
            all = await store.GetAllAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && this.IsStarting())
        {
            // Not kept, so the rules count as soon as they can be read.
            logger.LogWarning(ex, "Doctype Rules: the rules cannot be read while Umbraco is starting, so no page is protected yet.");
            return ProtectedTypes.None;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Doctype Rules: the rules cannot be read. Unpublishing and deleting are refused until they can.");
            throw;
        }

        foreach (Guid key in all.Where(pair => pair.Value is null).Select(pair => pair.Key))
        {
            logger.LogError(
                "Doctype Rules: the stored rules of document type {DocumentTypeKey} cannot be read, so its pages cannot be unpublished or deleted. To repair this, switch a rule on on the Rules tab of the document type and save it. Then switch off the rules you do not want and save again.",
                key);
        }

        // What a rule set that cannot be read protects is not known, so it counts as both rules.
        var types = new ProtectedTypes(
            all.Where(pair => pair.Value?.Document.PreventUnpublish ?? true).Select(pair => pair.Key).ToFrozenSet(),
            all.Where(pair => pair.Value?.Document.PreventDelete ?? true).Select(pair => pair.Key).ToFrozenSet());
        this.snapshot = new Snapshot(generation, types);
        return types;
    }

    // Package migrations can change content before the rules table is created. Umbraco 17.0 runs them at level Run, so
    // the level alone does not tell. The reason counts during start-up only: after a failed package migration it stays
    // an upgrade on a site that runs.
    private bool IsStarting() =>
        runtimeState.Level < RuntimeLevel.Run
        || (!startup.IsStarted
            && runtimeState.Reason is RuntimeLevelReason.UpgradeMigrations or RuntimeLevelReason.UpgradePackageMigrations);

    private sealed record Snapshot(long Generation, ProtectedTypes Types);
}
