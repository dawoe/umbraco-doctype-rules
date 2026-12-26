// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Persistence.SqlServer;

/// <summary>
/// Creates the context for <c>dotnet ef</c> with the SQL Server provider, so the tools need no running site or server.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<DocTypeRulesDbContext>
{
    /// <inheritdoc />
    public DocTypeRulesDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<DocTypeRulesDbContext>();
        new SqlServerRulesDatabaseProvider().ConfigureDbContext(options, "Server=localhost;Database=DocTypeRulesDesignTime;Integrated Security=true;TrustServerCertificate=true");
        return new DocTypeRulesDbContext(options.Options);
    }
}
