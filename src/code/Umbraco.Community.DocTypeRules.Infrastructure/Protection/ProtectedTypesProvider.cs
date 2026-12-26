// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Protection;

/// <summary>
/// The default <see cref="IProtectedTypesProvider"/>. It keeps one answer for as long as the rules cache is not
/// cleared, which happens on every server when rules change.
/// </summary>
/// <param name="store">The rules store.</param>
/// <param name="cache">The rules cache; its generation tells whether the kept answer is still current.</param>
internal sealed class ProtectedTypesProvider(IDocTypeRulesStore store, DocTypeRulesCache cache) : IProtectedTypesProvider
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

        IReadOnlyDictionary<Guid, DocTypeRuleSet> all = await store.GetAllAsync(ct);
        var types = new ProtectedTypes(
            all.Where(pair => pair.Value.Document.PreventUnpublish).Select(pair => pair.Key).ToFrozenSet(),
            all.Where(pair => pair.Value.Document.PreventDelete).Select(pair => pair.Key).ToFrozenSet());
        this.snapshot = new Snapshot(generation, types);
        return types;
    }

    private sealed record Snapshot(long Generation, ProtectedTypes Types);
}
