// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;

namespace Umbraco.Community.DocTypeRules.Core.Persistence;

/// <summary>
/// Configures the rules database context for one database provider.
/// </summary>
public interface IRulesDatabaseProvider
{
    /// <summary>
    /// Gets the name of the Umbraco database provider that is served.
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Configures the database context options, including where the migrations of this provider live.
    /// </summary>
    /// <param name="options">The options builder.</param>
    /// <param name="connectionString">The connection string.</param>
    void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString);
}
