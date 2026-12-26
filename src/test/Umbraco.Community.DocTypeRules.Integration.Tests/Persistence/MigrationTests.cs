// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Community.DocTypeRules.Core.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Persistence;

/// <summary>
/// Tests the migrations of <see cref="DocTypeRulesDbContext"/> against a real database.
/// </summary>
/// <param name="database">The database to run on.</param>
internal sealed class MigrationTests(RulesDatabase database) : RulesDatabaseFixture(database)
{
    /// <summary>
    /// Migrating creates the rules table.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Migrating_creates_the_rules_table()
    {
        await using DocTypeRulesDbContext dbContext = this.CreateContext();

        Assert.That(await this.GetTableNamesAsync(dbContext), Does.Contain("docTypeRules").And.Contain("__docTypeRulesMigrations"));
    }

    /// <summary>
    /// A document type can have only one row.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_document_type_can_have_only_one_row()
    {
        var key = Guid.NewGuid();
        await using (DocTypeRulesDbContext dbContext = this.CreateContext())
        {
            dbContext.Records.Add(CreateRecord(key, "{}"));
            await dbContext.SaveChangesAsync();
        }

        await using DocTypeRulesDbContext second = this.CreateContext();
        second.Records.Add(CreateRecord(key, "{}"));

        Assert.That(async () => await second.SaveChangesAsync(), Throws.InstanceOf<DbUpdateException>());
    }

    /// <summary>
    /// The key of the document type is the primary key, so a row has the same identity in every environment.
    /// </summary>
    [Test]
    public void The_document_type_key_is_the_primary_key()
    {
        using DocTypeRulesDbContext dbContext = this.CreateContext();

        var key = dbContext.Model.FindEntityType(typeof(DocTypeRulesRecord))!.FindPrimaryKey()!;

        Assert.That(key.Properties.Select(p => p.Name), Is.EqualTo(new[] { nameof(DocTypeRulesRecord.DocumentTypeKey) }));
        Assert.That(dbContext.Model.FindEntityType(typeof(DocTypeRulesRecord))!.GetProperties().Select(p => p.Name), Has.No.Member("Id"));
    }

    /// <summary>
    /// A large rules value round trips.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_large_rules_value_round_trips()
    {
        var key = Guid.NewGuid();
        var rules = new string('r', 100_000);
        await using (DocTypeRulesDbContext dbContext = this.CreateContext())
        {
            dbContext.Records.Add(CreateRecord(key, rules));
            await dbContext.SaveChangesAsync();
        }

        await using DocTypeRulesDbContext reader = this.CreateContext();
        DocTypeRulesRecord record = await reader.Records.AsNoTracking().SingleAsync(r => r.DocumentTypeKey == key);

        Assert.That(record.Rules, Is.EqualTo(rules));
    }

    private static DocTypeRulesRecord CreateRecord(Guid documentTypeKey, string rules) =>
        new() { DocumentTypeKey = documentTypeKey, SchemaVersion = 1, Rules = rules, Updated = DateTime.UtcNow };
}
