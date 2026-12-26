// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Community.DocTypeRules.Core.Persistence;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Protection;

/// <summary>
/// Tests the registered <see cref="IProtectedTypesProvider"/> on a booted Umbraco.
/// </summary>
[TestFixture]
internal sealed class ProtectedTypesProviderBootTests : DocTypeRulesTestBase
{
    /// <summary>
    /// After the boot the site counts as started, so rules that cannot be read no longer mean that nothing is protected.
    /// </summary>
    [Test]
    public void The_site_counts_as_started_after_the_boot() =>
        Assert.That(this.GetRequiredService<RulesStartupState>().IsStarted, Is.True);

    /// <summary>
    /// A rule saved through the store shows in the next answer.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_saved_rule_shows_in_the_protected_types()
    {
        IProtectedTypesProvider provider = this.GetRequiredService<IProtectedTypesProvider>();
        var key = Guid.NewGuid();
        Assert.That((await provider.GetAsync(CancellationToken.None)).IsEmpty, Is.True);

        await this.GetRequiredService<IDocTypeRulesStore>()
            .SaveAsync(key, new DocTypeRuleSet { Document = new() { PreventUnpublish = true } }, CancellationToken.None);

        ProtectedTypes types = await provider.GetAsync(CancellationToken.None);
        Assert.That(types.PreventUnpublish, Is.EquivalentTo(new[] { key }));
    }

    /// <summary>
    /// A row that cannot be read protects its document type until its rules are saved again.
    /// </summary>
    /// <param name="preventDelete">Whether the saved rules have a rule; without one the row is removed.</param>
    /// <returns>A task.</returns>
    [TestCase(true)]
    [TestCase(false)]
    public async Task Saving_the_rules_again_repairs_a_row_that_cannot_be_read(bool preventDelete)
    {
        var key = Guid.NewGuid();
        await using (DocTypeRulesDbContext dbContext =
            await this.GetRequiredService<IDbContextFactory<DocTypeRulesDbContext>>().CreateDbContextAsync())
        {
            dbContext.Records.Add(new DocTypeRulesRecord { DocumentTypeKey = key, SchemaVersion = 1, Rules = "{not json", Updated = DateTime.UtcNow });
            await dbContext.SaveChangesAsync();
        }

        IProtectedTypesProvider provider = this.GetRequiredService<IProtectedTypesProvider>();
        ProtectedTypes before = await provider.GetAsync(CancellationToken.None);

        await this.GetRequiredService<IDocTypeRulesStore>()
            .SaveAsync(key, new DocTypeRuleSet { Document = new() { PreventDelete = preventDelete } }, CancellationToken.None);
        ProtectedTypes after = await provider.GetAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(before.PreventUnpublish, Is.EquivalentTo(new[] { key }));
            Assert.That(before.PreventDelete, Is.EquivalentTo(new[] { key }));
            Assert.That(after.PreventUnpublish, Is.Empty);
            Assert.That(after.PreventDelete, Is.EquivalentTo(preventDelete ? new[] { key } : []));
        });
    }
}
