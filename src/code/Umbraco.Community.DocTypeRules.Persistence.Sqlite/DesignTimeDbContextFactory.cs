// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Persistence.Sqlite;

/// <summary>
/// Creates the context for <c>dotnet ef</c> with the SQLite provider, so the tools need no running site.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<DocTypeRulesDbContext>
{
    /// <inheritdoc />
    public DocTypeRulesDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<DocTypeRulesDbContext>();
        new SqliteRulesDatabaseProvider().ConfigureDbContext(options, "Data Source=:memory:");
        return new DocTypeRulesDbContext(options.Options);
    }
}
