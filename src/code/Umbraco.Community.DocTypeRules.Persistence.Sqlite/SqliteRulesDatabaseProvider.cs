// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Community.DocTypeRules.Core.Persistence;

namespace Umbraco.Community.DocTypeRules.Persistence.Sqlite;

/// <summary>
/// The rules database provider for SQLite.
/// </summary>
public sealed class SqliteRulesDatabaseProvider : IRulesDatabaseProvider
{
    /// <inheritdoc />
    public string ProviderName => "Microsoft.Data.Sqlite";

    /// <inheritdoc />
    public void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.UseSqlite(connectionString, sqlite => sqlite
            .MigrationsAssembly(typeof(SqliteRulesDatabaseProvider).Assembly.GetName().Name)
            .MigrationsHistoryTable(PersistenceConstants.MigrationsHistoryTable));
    }
}
