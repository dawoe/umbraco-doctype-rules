// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Community.DocTypeRules.Core.Persistence;

namespace Umbraco.Community.DocTypeRules.Persistence.SqlServer;

/// <summary>
/// Registers the SQL Server rules database provider. It is added next to other providers (not TryAdd), so a provider
/// registered later for the same name replaces it.
/// </summary>
internal sealed class SqlServerPersistenceComposer : IComposer
{
    /// <inheritdoc />
    public void Compose(IUmbracoBuilder builder) => builder.Services.AddSingleton<IRulesDatabaseProvider, SqlServerRulesDatabaseProvider>();
}
