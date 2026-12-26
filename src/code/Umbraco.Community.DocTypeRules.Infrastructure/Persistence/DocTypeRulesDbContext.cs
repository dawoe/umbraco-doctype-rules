// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Community.DocTypeRules.Core.Persistence;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

/// <summary>
/// The EF Core context of the package. Public because the provider projects hold its migrations.
/// </summary>
/// <param name="options">The options, configured by the selected <see cref="IRulesDatabaseProvider"/>.</param>
public class DocTypeRulesDbContext(DbContextOptions<DocTypeRulesDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Gets the rules per document type.
    /// </summary>
    public DbSet<DocTypeRulesRecord> Records => this.Set<DocTypeRulesRecord>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<DocTypeRulesRecord>(entity =>
        {
            entity.ToTable(PersistenceConstants.TableName);
            entity.HasKey(e => e.DocumentTypeKey);

            // The key comes from the document type; the database never generates it.
            entity.Property(e => e.DocumentTypeKey).ValueGeneratedNever();
            entity.Property(e => e.Rules).IsRequired();

            // The databases do not store the kind; the value is always written as UTC.
            entity.Property(e => e.Updated).HasConversion(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        });
    }
}
