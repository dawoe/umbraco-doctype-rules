// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Community.DocTypeRules.Core.Persistence;

namespace Umbraco.Community.DocTypeRules.Persistence.SqlServer;

/// <summary>
/// The rules database provider for SQL Server.
/// </summary>
public sealed class SqlServerRulesDatabaseProvider : IRulesDatabaseProvider
{
    /// <inheritdoc />
    public string ProviderName => "Microsoft.Data.SqlClient";

    /// <inheritdoc />
    public void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.UseSqlServer(connectionString, sqlServer => sqlServer
            .MigrationsAssembly(typeof(SqlServerRulesDatabaseProvider).Assembly.GetName().Name)
            .MigrationsHistoryTable(PersistenceConstants.MigrationsHistoryTable, "dbo"));
    }
}
