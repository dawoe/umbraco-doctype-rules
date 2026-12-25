// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Cache;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Announces a change through Umbraco's distributed cache, which runs <see cref="DocTypeRulesCacheRefresher"/> on
/// this server at once and on the other servers when they synchronize.
/// </summary>
/// <param name="distributedCache">Umbraco's distributed cache.</param>
internal sealed class DistributedRulesChangeNotifier(DistributedCache distributedCache) : IRulesChangeNotifier
{
    /// <inheritdoc />
    public void Notify(Guid documentTypeKey) =>
        distributedCache.RefreshByPayload(DocTypeRulesCacheRefresher.UniqueId, [new DocTypeRulesCachePayload(documentTypeKey)]);
}
